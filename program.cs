using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using CsvHelper;
using CsvHelper.Configuration;
using System.Globalization;
using System.Text;
using System.Threading.RateLimiting;

var builder = WebApplication.CreateBuilder(args);

// Configure logging
builder.Logging.ClearProviders();
builder.Logging.AddConsole();
builder.Logging.AddDebug();
if (builder.Environment.IsProduction())
{
    builder.Logging.AddJsonConsole();
}

// Add health checks
builder.Services.AddHealthChecks();

// Add OpenAPI and Swagger for Power Automate
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(c =>
{
    c.SwaggerDoc("v1", new() {
        Title = "CSV Processing API",
        Version = "v1",
        Description = "API for CSV to JSON conversion and data manipulation for Power Automate"
    });
});

// Add CORS
builder.Services.AddCors(options =>
{
    options.AddDefaultPolicy(policy =>
    {
        var allowedOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>();

        if (allowedOrigins?.Length > 0)
        {
            // Production: Use specific origins
            policy.WithOrigins(allowedOrigins)
                  .AllowAnyMethod()
                  .AllowAnyHeader();
        }
        else
        {
            // Development: Allow all origins
            policy.AllowAnyOrigin()
                  .AllowAnyMethod()
                  .AllowAnyHeader();
        }
    });
});

// Add Rate Limiting
builder.Services.AddRateLimiter(options =>
{
    var permitLimit = builder.Configuration.GetValue<int>("RateLimit:PermitLimit", 100);
    var windowSeconds = builder.Configuration.GetValue<int>("RateLimit:Window", 60);

    options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(context =>
        RateLimitPartition.GetFixedWindowLimiter(
            partitionKey: context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            factory: _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = permitLimit,
                Window = TimeSpan.FromSeconds(windowSeconds),
                QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
                QueueLimit = 0
            }));

    options.OnRejected = async (context, _) =>
    {
        context.HttpContext.Response.StatusCode = 429;
        await context.HttpContext.Response.WriteAsJsonAsync(new
        {
            Success = false,
            Error = "Too many requests. Please try again later."
        });
    };
});

var app = builder.Build();

// Global error handling middleware
app.UseExceptionHandler(errorApp =>
{
    errorApp.Run(async context =>
    {
        context.Response.StatusCode = 500;
        context.Response.ContentType = "application/json";

        var error = context.Features.Get<Microsoft.AspNetCore.Diagnostics.IExceptionHandlerFeature>();
        if (error != null)
        {
            var logger = context.RequestServices.GetRequiredService<ILogger<Program>>();
            logger.LogError(error.Error, "Unhandled exception occurred");

            await context.Response.WriteAsJsonAsync(new
            {
                Success = false,
                Error = app.Environment.IsDevelopment()
                    ? error.Error.Message
                    : "An internal server error occurred. Please try again later."
            });
        }
    });
});

// Configure Swagger UI
app.UseSwagger();
app.UseSwaggerUI(c =>
{
    c.SwaggerEndpoint("/swagger/v1/swagger.json", "CSV Processing API V1");
    c.RoutePrefix = string.Empty; // Swagger UI at root
});

app.UseCors();
app.UseRateLimiter();
app.UseHttpsRedirection();

// Map health check endpoint
app.MapHealthChecks("/health");


// ===== CSV OPERATIONS ENDPOINTS =====

// Convert CSV to JSON
app.MapPost("/api/csv/to-json", ([FromBody] CsvToJsonRequest request) =>
{
    try
    {
        var records = ParseCsv(request.CsvContent);
        return Results.Ok(new {
            Success = true,
            Data = records,
            RowCount = records.Count
        });
    }
    catch (Exception ex)
    {
        return Results.BadRequest(new { Success = false, Error = ex.Message });
    }
})
.WithName("ConvertCsvToJson")
.WithTags("CSV Conversion")
.WithSummary("Convert CSV to JSON")
.WithDescription("Converts CSV content to JSON array of objects");

// Append CSV rows
app.MapPost("/api/csv/append", ([FromBody] CsvAppendRequest request) =>
{
    try
    {
        var existingRecords = ParseCsv(request.ExistingCsvContent);
        var newRecords = ParseCsv(request.NewCsvContent);

        // Combine all records
        var allRecords = existingRecords.Concat(newRecords).ToList();

        return Results.Ok(new {
            Success = true,
            Data = allRecords,
            CsvOutput = GenerateCsv(allRecords),
            TotalRows = allRecords.Count,
            ExistingRows = existingRecords.Count,
            NewRows = newRecords.Count
        });
    }
    catch (Exception ex)
    {
        return Results.BadRequest(new { Success = false, Error = ex.Message });
    }
})
.WithName("AppendCsv")
.WithTags("Data Ingestion")
.WithSummary("Append new CSV rows to existing CSV")
.WithDescription("Combines two CSV files by appending new rows to existing data");

// Add date column from filename
app.MapPost("/api/csv/add-date-from-filename", ([FromBody] AddDateFromFilenameRequest request) =>
{
    try
    {
        var records = ParseCsv(request.CsvContent);

        // Extract date from filename (supports multiple formats)
        string? extractedDate = null;
        var filename = request.Filename ?? "";

        // Try to find date patterns in filename
        // Pattern 1: MMDDYYYY (like "10082025")
        var match1 = System.Text.RegularExpressions.Regex.Match(filename, @"(\d{8})");
        if (match1.Success)
        {
            var dateStr = match1.Groups[1].Value;
            // Parse as MMDDYYYY
            if (dateStr.Length == 8)
            {
                var month = dateStr.Substring(0, 2);
                var day = dateStr.Substring(2, 2);
                var year = dateStr.Substring(4, 4);
                extractedDate = $"{month}/{day}/{year}";
            }
        }

        // Pattern 2: YYYY-MM-DD or YYYYMMDD
        var match2 = System.Text.RegularExpressions.Regex.Match(filename, @"(\d{4})-?(\d{2})-?(\d{2})");
        if (!match1.Success && match2.Success)
        {
            var year = match2.Groups[1].Value;
            var month = match2.Groups[2].Value;
            var day = match2.Groups[3].Value;
            extractedDate = $"{month}/{day}/{year}";
        }

        // Use provided date if extraction failed
        if (string.IsNullOrEmpty(extractedDate))
        {
            extractedDate = request.DefaultDate ?? DateTime.Now.ToString("MM/dd/yyyy");
        }

        // Add date as first column to all rows
        var result = records.Select(record =>
        {
            var newRecord = new Dictionary<string, object>
            {
                [request.DateColumnName ?? "Date"] = extractedDate
            };

            foreach (var kvp in record)
            {
                newRecord[kvp.Key] = kvp.Value;
            }

            return newRecord;
        }).ToList();

        return Results.Ok(new {
            Success = true,
            ExtractedDate = extractedDate,
            Data = result,
            CsvOutput = GenerateCsv(result),
            RowCount = result.Count
        });
    }
    catch (Exception ex)
    {
        return Results.BadRequest(new { Success = false, Error = ex.Message });
    }
})
.WithName("AddDateFromFilename")
.WithTags("Data Ingestion")
.WithSummary("Add date column from filename")
.WithDescription("Extracts date from filename (MMDDYYYY or YYYYMMDD format) and adds as first column in MM/dd/yyyy format");

// Power Query for Pizza Rolls 
app.MapPost("/api/csv/power-query-pizza-rolls", ([FromBody] PowerQueryRequestPizzaRolls request) =>
{
    try
    {
        var records = ParseCsv(request.CsvContent);

        // 1. Select Columns (like Table.SelectColumns)
        if (request.SelectColumns?.Any() == true)
        {
            records = records.Select(r =>
                request.SelectColumns.Where(col => r.ContainsKey(col))
                    .ToDictionary(col => col, col => r[col])
            ).ToList();
        }

        // 2. Rename Columns (like Table.RenameColumns)
        if (request.RenameColumns?.Any() == true)
        {
            records = records.Select(r =>
            {
                var renamed = new Dictionary<string, object>();
                foreach (var kvp in r)
                {
                    var newName = request.RenameColumns.FirstOrDefault(rc => rc.OldName == kvp.Key)?.NewName ?? kvp.Key;
                    renamed[newName] = kvp.Value;
                }
                return renamed;
            }).ToList();
        }

        // 3. Change Column Types (like Table.TransformColumnTypes)
        if (request.ChangeTypes?.Any() == true)
        {
            foreach (var record in records)
            {
                foreach (var typeChange in request.ChangeTypes)
                {
                    if (record.ContainsKey(typeChange.Column))
                    {
                        var value = record[typeChange.Column]?.ToString();
                        record[typeChange.Column] = typeChange.Type?.ToLower() switch
                        {
                            "text" => value ?? "",
                            "number" => decimal.TryParse(value, out var num) ? num : 0,
                            "int" => int.TryParse(value, out var intVal) ? intVal : 0,
                            "date" => DateTime.TryParse(value, out var date) ? date.ToString("yyyy-MM-dd") : (value ?? ""),
                            _ => value ?? ""
                        };
                    }
                }
            }
        }

        // 4. Add Calculated Columns (like Table.AddColumn with conditional logic)
        if (request.AddColumns?.Any() == true)
        {
            foreach (var record in records)
            {
                foreach (var calc in request.AddColumns)
                {
                    if (string.IsNullOrEmpty(calc.NewColumnName)) continue;

                    // Support conditional calculations based on text contains
                    if (calc.Conditions?.Any() == true)
                    {
                        var sourceValue = record.ContainsKey(calc.SourceColumn)
                            ? record[calc.SourceColumn]?.ToString() ?? ""
                            : "";

                        object result = calc.DefaultValue ?? 0;

                        foreach (var condition in calc.Conditions)
                        {
                            bool matches = condition.Operator?.ToLower() switch
                            {
                                "contains" => sourceValue.Contains(condition.Value, StringComparison.OrdinalIgnoreCase),
                                "equals" => sourceValue.Equals(condition.Value, StringComparison.OrdinalIgnoreCase),
                                "startswith" => sourceValue.StartsWith(condition.Value, StringComparison.OrdinalIgnoreCase),
                                "endswith" => sourceValue.EndsWith(condition.Value, StringComparison.OrdinalIgnoreCase),
                                _ => false
                            };

                            if (matches)
                            {
                                result = condition.Result;
                                break;
                            }
                        }

                        record[calc.NewColumnName] = result;
                    }
                    // Simple calculation between two columns
                    else if (!string.IsNullOrEmpty(calc.Operation))
                    {
                        var val1 = record.ContainsKey(calc.SourceColumn) && decimal.TryParse(record[calc.SourceColumn]?.ToString(), out var v1) ? v1 : 0;
                        var val2 = !string.IsNullOrEmpty(calc.SecondColumn) && record.ContainsKey(calc.SecondColumn) && decimal.TryParse(record[calc.SecondColumn]?.ToString(), out var v2) ? v2 : 0;

                        record[calc.NewColumnName] = calc.Operation.ToLower() switch
                        {
                            "multiply" => val1 * val2,
                            "add" => val1 + val2,
                            "subtract" => val1 - val2,
                            "divide" => val2 != 0 ? val1 / val2 : 0,
                            _ => 0
                        };
                    }
                }
            }
        }

        // 5. Remove Top/Bottom Rows (like Table.RemoveFirstN/Table.RemoveLastN)
        if (request.RemoveTopRows > 0)
            records = records.Skip(request.RemoveTopRows).ToList();

        if (request.RemoveBottomRows > 0)
            records = records.SkipLast(request.RemoveBottomRows).ToList();

        return Results.Ok(new {
            Success = true,
            Data = records,
            CsvOutput = GenerateCsv(records),
            RowCount = records.Count
        });
    }
    catch (Exception ex)
    {
        return Results.BadRequest(new { Success = false, Error = ex.Message });
    }
})
.WithName("PowerQueryOperations")
.WithTags("Power Query")
.WithSummary("Apply Power Query-like transformations")
.WithDescription("Replicate Power BI M code operations: select columns, rename, change types, add calculated columns, remove rows");

// clean and normalize CSV data then convert to JSON
app.MapPost("/api/csv/clean", ([FromBody] CsvCleanRequest request) =>
{
    try
    {
        var records = ParseCsv(request.CsvContent);
        var cleaned = new List<Dictionary<string, object>>();

        foreach (var record in records)
        {
            var cleanedRecord = new Dictionary<string, object>();

            foreach (var kvp in record)
            {
                var value = kvp.Value?.ToString() ?? "";

                // Apply cleaning based on selected operations
                if (request.Operations?.Contains("trim") == true)
                    value = value.Trim();

                if (request.Operations?.Contains("removeEmptyRows") == true && string.IsNullOrWhiteSpace(value))
                    continue;

                if (request.Operations?.Contains("uppercase") == true)
                    value = value.ToUpper();

                if (request.Operations?.Contains("lowercase") == true)
                    value = value.ToLower();

                cleanedRecord[kvp.Key] = value;
            }

            if (cleanedRecord.Any())
                cleaned.Add(cleanedRecord);
        }

        return Results.Ok(new {
            Success = true,
            Data = cleaned,
            CsvOutput = GenerateCsv(cleaned),
            RowCount = cleaned.Count
        });
    }
    catch (Exception ex)
    {
        return Results.BadRequest(new { Success = false, Error = ex.Message });
    }
})
.WithName("CleanCsv")
.WithTags("Data Cleaning")
.WithSummary("Clean and normalize CSV data")
.WithDescription("Apply cleaning operations: trim, removeEmptyRows, uppercase, lowercase");

// Transform CSV columns
app.MapPost("/api/csv/transform", ([FromBody] CsvTransformRequest request) =>
{
    try
    {
        var records = ParseCsv(request.CsvContent);
        var transformed = new List<Dictionary<string, object>>();

        foreach (var record in records)
        {
            var newRecord = new Dictionary<string, object>();
            
            foreach (var mapping in request.ColumnMappings)
            {
                if (record.ContainsKey(mapping.SourceColumn))
                {
                    var value = record[mapping.SourceColumn];
                    
                    // Apply transformation
                    value = mapping.TransformationType?.ToLower() switch
                    {
                        "uppercase" => value?.ToString()?.ToUpper(),
                        "lowercase" => value?.ToString()?.ToLower(),
                        "trim" => value?.ToString()?.Trim(),
                        "date" => ParseDate(value?.ToString() ?? ""),
                        "number" => ParseNumber(value?.ToString() ?? ""),
                        _ => value
                    };

                    newRecord[mapping.TargetColumn ?? mapping.SourceColumn] = value ?? "";
                }
            }
            
            transformed.Add(newRecord);
        }

        return Results.Ok(new { 
            Success = true, 
            Data = transformed,
            CsvOutput = GenerateCsv(transformed)
        });
    }
    catch (Exception ex)
    {
        return Results.BadRequest(new { Success = false, Error = ex.Message });
    }
})
.WithName("TransformCsv")
.WithTags("CSV Operations");

// Filter CSV rows
app.MapPost("/api/csv/filter", ([FromBody] CsvFilterRequest request) =>
{
    try
    {
        var records = ParseCsv(request.CsvContent);
        var filtered = new List<Dictionary<string, object>>();

        foreach (var record in records)
        {
            bool matchesAllConditions = true;

            foreach (var condition in request.Conditions)
            {
                if (!record.ContainsKey(condition.Column))
                {
                    matchesAllConditions = false;
                    break;
                }

                var value = record[condition.Column]?.ToString() ?? "";
                
                bool matches = condition.Operator?.ToLower() switch
                {
                    "equals" => value.Equals(condition.Value, StringComparison.OrdinalIgnoreCase),
                    "contains" => value.Contains(condition.Value, StringComparison.OrdinalIgnoreCase),
                    "startswith" => value.StartsWith(condition.Value, StringComparison.OrdinalIgnoreCase),
                    "endswith" => value.EndsWith(condition.Value, StringComparison.OrdinalIgnoreCase),
                    "greaterthan" => decimal.TryParse(value, out var v1) && decimal.TryParse(condition.Value, out var c1) && v1 > c1,
                    "lessthan" => decimal.TryParse(value, out var v2) && decimal.TryParse(condition.Value, out var c2) && v2 < c2,
                    "notempty" => !string.IsNullOrWhiteSpace(value),
                    _ => false
                };

                if (!matches)
                {
                    matchesAllConditions = false;
                    break;
                }
            }

            if (matchesAllConditions)
            {
                filtered.Add(record);
            }
        }

        return Results.Ok(new { 
            Success = true, 
            Data = filtered,
            CsvOutput = GenerateCsv(filtered),
            RowCount = filtered.Count
        });
    }
    catch (Exception ex)
    {
        return Results.BadRequest(new { Success = false, Error = ex.Message });
    }
})
.WithName("FilterCsv")
.WithTags("CSV Operations");

// Aggregate/Group CSV data
app.MapPost("/api/csv/aggregate", ([FromBody] CsvAggregateRequest request) =>
{
    try
    {
        var records = ParseCsv(request.CsvContent);
        var grouped = records.GroupBy(r => 
        {
            var key = new StringBuilder();
            foreach (var col in request.GroupByColumns)
            {
                key.Append(r.ContainsKey(col) ? r[col]?.ToString() : "");
                key.Append("|");
            }
            return key.ToString();
        });

        var aggregated = new List<Dictionary<string, object>>();

        foreach (var group in grouped)
        {
            var result = new Dictionary<string, object>();
            var firstRecord = group.First();
            
            // Add group by columns
            foreach (var col in request.GroupByColumns)
            {
                if (firstRecord.ContainsKey(col))
                    result[col] = firstRecord[col];
            }

            // Add aggregations
            foreach (var agg in request.Aggregations)
            {
                if (string.IsNullOrEmpty(agg.Column)) continue;

                var values = group
                    .Where(r => r.ContainsKey(agg.Column))
                    .Select(r => r[agg.Column]?.ToString())
                    .Where(v => !string.IsNullOrEmpty(v))
                    .ToList();

                object aggValue = agg.Function?.ToLower() switch
                {
                    "count" => values.Count,
                    "sum" => values.Sum(v => decimal.TryParse(v, out var d) ? d : 0),
                    "avg" => values.Any() ? values.Average(v => decimal.TryParse(v, out var d) ? d : 0) : 0,
                    "min" => values.Min(v => decimal.TryParse(v, out var d) ? d : 0),
                    "max" => values.Max(v => decimal.TryParse(v, out var d) ? d : 0),
                    "concat" => string.Join(", ", values),
                    _ => 0
                };

                result[agg.OutputColumn ?? $"{agg.Column}_{agg.Function}"] = aggValue;
            }

            aggregated.Add(result);
        }

        return Results.Ok(new { 
            Success = true, 
            Data = aggregated,
            CsvOutput = GenerateCsv(aggregated)
        });
    }
    catch (Exception ex)
    {
        return Results.BadRequest(new { Success = false, Error = ex.Message });
    }
})
.WithName("AggregateCsv")
.WithTags("CSV Operations");

// Merge/Join CSVs
app.MapPost("/api/csv/merge", ([FromBody] CsvMergeRequest request) =>
{
    try
    {
        var leftRecords = ParseCsv(request.LeftCsvContent);
        var rightRecords = ParseCsv(request.RightCsvContent);
        var merged = new List<Dictionary<string, object>>();

        foreach (var leftRecord in leftRecords)
        {
            var matchingRightRecords = rightRecords.Where(r => 
                r.ContainsKey(request.RightKeyColumn) && 
                leftRecord.ContainsKey(request.LeftKeyColumn) &&
                r[request.RightKeyColumn]?.ToString()?.Equals(
                    leftRecord[request.LeftKeyColumn]?.ToString(), 
                    StringComparison.OrdinalIgnoreCase) == true
            ).ToList();

            if (matchingRightRecords.Any())
            {
                foreach (var rightRecord in matchingRightRecords)
                {
                    var mergedRecord = new Dictionary<string, object>(leftRecord);
                    foreach (var kvp in rightRecord)
                    {
                        if (!mergedRecord.ContainsKey(kvp.Key))
                            mergedRecord[kvp.Key] = kvp.Value;
                        else
                            mergedRecord[$"Right_{kvp.Key}"] = kvp.Value;
                    }
                    merged.Add(mergedRecord);
                }
            }
            else if (request.JoinType?.ToLower() == "left")
            {
                merged.Add(new Dictionary<string, object>(leftRecord));
            }
        }

        return Results.Ok(new { 
            Success = true, 
            Data = merged,
            CsvOutput = GenerateCsv(merged)
        });
    }
    catch (Exception ex)
    {
        return Results.BadRequest(new { Success = false, Error = ex.Message });
    }
})
.WithName("MergeCsv")
.WithTags("CSV Operations");

// Split CSV into batches
app.MapPost("/api/csv/split", ([FromBody] CsvSplitRequest request) =>
{
    try
    {
        var records = ParseCsv(request.CsvContent);
        var batches = new List<List<Dictionary<string, object>>>();
        
        for (int i = 0; i < records.Count; i += request.BatchSize)
        {
            batches.Add(records.Skip(i).Take(request.BatchSize).ToList());
        }

        var result = batches.Select((batch, index) => new
        {
            BatchNumber = index + 1,
            RowCount = batch.Count,
            CsvContent = GenerateCsv(batch)
        }).ToList();

        return Results.Ok(new { 
            Success = true, 
            TotalBatches = batches.Count,
            Batches = result
        });
    }
    catch (Exception ex)
    {
        return Results.BadRequest(new { Success = false, Error = ex.Message });
    }
})
.WithName("SplitCsv")
.WithTags("CSV Operations");

app.Run();

// ===== HELPER METHODS =====

static List<Dictionary<string, object>> ParseCsv(string csvContent)
{
    using var reader = new StringReader(csvContent);
    using var csv = new CsvReader(reader, new CsvConfiguration(CultureInfo.InvariantCulture)
    {
        HasHeaderRecord = true,
        TrimOptions = TrimOptions.Trim
    });

    var records = new List<Dictionary<string, object>>();
    csv.Read();
    csv.ReadHeader();
    var headers = csv.HeaderRecord ?? Array.Empty<string>();

    while (csv.Read())
    {
        var record = new Dictionary<string, object>();
        foreach (var header in headers)
        {
            record[header] = csv.GetField(header) ?? "";
        }
        records.Add(record);
    }

    return records;
}

static string GenerateCsv(List<Dictionary<string, object>> records)
{
    if (!records.Any()) return "";

    using var writer = new StringWriter();
    using var csv = new CsvWriter(writer, CultureInfo.InvariantCulture);

    var headers = records.First().Keys.ToList();
    foreach (var header in headers)
    {
        csv.WriteField(header);
    }
    csv.NextRecord();

    foreach (var record in records)
    {
        foreach (var header in headers)
        {
            csv.WriteField(record.ContainsKey(header) ? record[header] : "");
        }
        csv.NextRecord();
    }

    return writer.ToString();
}

static object ParseDate(string value)
{
    if (DateTime.TryParse(value, out var date))
        return date.ToString("yyyy-MM-dd");
    return value;
}

static object ParseNumber(string value)
{
    if (decimal.TryParse(value, out var number))
        return number;
    return value;
}

// ===== REQUEST MODELS =====

public record CsvToJsonRequest(
    string CsvContent
);

public record CsvAppendRequest(
    string ExistingCsvContent,
    string NewCsvContent
);

public record AddDateFromFilenameRequest(
    string CsvContent,
    string? Filename,
    string? DateColumnName,
    string? DefaultDate
);

public record CsvCleanRequest(
    string CsvContent,
    List<string>? Operations
);

public record PowerQueryRequestPizzaRolls(
    string CsvContent,
    List<string>? SelectColumns,
    List<ColumnRename>? RenameColumns,
    List<TypeChange>? ChangeTypes,
    List<CalculatedColumn>? AddColumns,
    int RemoveTopRows,
    int RemoveBottomRows
);

public record ColumnRename(
    string OldName,
    string NewName
);

public record TypeChange(
    string Column,
    string Type
);

public record CalculatedColumn(
    string NewColumnName,
    string SourceColumn,
    string? SecondColumn,
    string? Operation,
    List<ColumnCondition>? Conditions,
    object? DefaultValue
);

public record ColumnCondition(
    string Operator,
    string Value,
    object Result
);

public record CsvTransformRequest(
    string CsvContent,
    List<ColumnMapping> ColumnMappings
);

public record ColumnMapping(
    string SourceColumn,
    string? TargetColumn,
    string? TransformationType
);

public record CsvFilterRequest(
    string CsvContent,
    List<FilterCondition> Conditions
);

public record FilterCondition(
    string Column,
    string Operator,
    string Value
);

public record CsvAggregateRequest(
    string CsvContent,
    List<string> GroupByColumns,
    List<Aggregation> Aggregations
);

public record Aggregation(
    string Column,
    string Function,
    string? OutputColumn
);

public record CsvMergeRequest(
    string LeftCsvContent,
    string RightCsvContent,
    string LeftKeyColumn,
    string RightKeyColumn,
    string? JoinType
);

public record CsvSplitRequest(
    string CsvContent,
    int BatchSize
);