# CSV Processor API

A powerful REST API for CSV data manipulation and transformation, designed for Power Automate integration.

## 🚀 Features

### CSV Conversion
- **Convert CSV to JSON** - Transform CSV data into JSON format for easier manipulation

### Data Ingestion
- **Add Date from Filename** - Automatically extract dates from filenames (MMDDYYYY or YYYYMMDD) and add as first column
- **Append CSV Files** - Combine existing CSV data with new rows

### Data Cleaning
- **Clean & Normalize** - Apply operations like trim, removeEmptyRows, uppercase, lowercase

### Power Query Operations
- **Pizza Roll Query** - Custom Power Query transformations for Pizza Roll data analysis
  - Select specific columns
  - Rename columns
  - Change data types
  - Add calculated columns with conditional logic
  - Remove top/bottom rows

### CSV Operations
- **Transform** - Map and transform columns with type conversions
- **Filter** - Apply conditional filters to rows
- **Aggregate** - Group and aggregate data (SUM, COUNT, AVG, MIN, MAX)
- **Merge** - Join two CSV files on key columns
- **Split** - Divide large CSV files into smaller batches

## 📋 API Endpoints

### Data Ingestion

#### POST `/api/csv/append`
Combines two CSV files by appending new rows to existing data.

**Request:**
```json
{
  "ExistingCsvContent": "Name,Age\nJohn,30",
  "NewCsvContent": "Name,Age\nJane,25"
}
```

#### POST `/api/csv/add-date-from-filename`
Extracts date from filename and adds as first column.

**Request:**
```json
{
  "CsvContent": "Store,Sales\nStore1,1500",
  "Filename": "10082025 daily store sales.csv",
  "DateColumnName": "Date",
  "DefaultDate": null
}
```

**Response:**
```json
{
  "Success": true,
  "ExtractedDate": "10/08/2025",
  "Data": [...],
  "CsvOutput": "Date,Store,Sales\n10/08/2025,Store1,1500"
}
```

### CSV Conversion

#### POST `/api/csv/to-json`
Converts CSV content to JSON array.

**Request:**
```json
{
  "CsvContent": "Name,Age\nJohn,30\nJane,25"
}
```

### Data Cleaning

#### POST `/api/csv/clean`
Clean and normalize CSV data.

**Request:**
```json
{
  "CsvContent": "Name,Age\n  John  ,30",
  "Operations": ["trim", "uppercase"]
}
```

### Power Query

#### POST `/api/csv/power-query-pizza-rolls`
Apply Power Query-like transformations (mimics Power BI M code).

**Request:**
```json
{
  "CsvContent": "ItemDesc,Column1\nPizza Roll 6pk,100",
  "SelectColumns": ["ItemDesc", "Column1"],
  "RenameColumns": [
    {"OldName": "ItemDesc", "NewName": "Item Description"},
    {"OldName": "Column1", "NewName": "Unified Count"}
  ],
  "ChangeTypes": [
    {"Column": "Unified Count", "Type": "int"}
  ],
  "AddColumns": [
    {
      "NewColumnName": "Pizza Roll Quantity",
      "SourceColumn": "Item Description",
      "Conditions": [
        {"Operator": "contains", "Value": "6", "Result": 6},
        {"Operator": "contains", "Value": "2", "Result": 2}
      ],
      "DefaultValue": 1
    },
    {
      "NewColumnName": "Calculated Quantity",
      "SourceColumn": "Pizza Roll Quantity",
      "SecondColumn": "Unified Count",
      "Operation": "multiply"
    }
  ],
  "RemoveTopRows": 0,
  "RemoveBottomRows": 1
}
```

### CSV Operations

#### POST `/api/csv/transform`
Transform CSV columns with mappings and type conversions.

#### POST `/api/csv/filter`
Filter CSV rows based on conditions.

#### POST `/api/csv/aggregate`
Group and aggregate CSV data.

#### POST `/api/csv/merge`
Merge/Join two CSV files.

#### POST `/api/csv/split`
Split CSV into batches.

## 🔧 Setup

### Prerequisites
- .NET 9.0 SDK
- Visual Studio 2022 or VS Code

### Installation

1. Clone the repository
2. Restore dependencies:
   ```bash
   dotnet restore
   ```
3. Build the project:
   ```bash
   dotnet build
   ```
4. Run the API:
   ```bash
   dotnet run
   ```

### Access the API

- **Swagger UI**: `http://localhost:5183`
- **OpenAPI Spec**: `http://localhost:5183/swagger/v1/swagger.json`

## 🔌 Power Automate Integration

### Creating a Custom Connector

1. Open Power Automate
2. Go to **Data** → **Custom connectors** → **New custom connector** → **Import an OpenAPI file**
3. Use the OpenAPI URL: `http://localhost:5183/swagger/v1/swagger.json` (or your deployed URL)
4. The connector will auto-discover all endpoints organized by category:
   - CSV Conversion
   - Data Ingestion
   - Data Cleaning
   - Power Query
   - CSV Operations

### Example Flow: Daily Sales Ingestion

1. **Trigger**: When a file is created (e.g., "10082025 daily store sales.csv")
2. **Action**: Add Date from Filename
   - CsvContent: Trigger file content
   - Filename: Trigger file name
3. **Action**: Get SharePoint file content
4. **Action**: Append CSV
   - ExistingCsvContent: SharePoint file
   - NewCsvContent: Output from step 2
5. **Action**: Update SharePoint file with combined data

## 📦 Dependencies

- **CsvHelper** (30.0.1) - CSV parsing and generation
- **Swashbuckle.AspNetCore** (6.5.0) - Swagger/OpenAPI documentation
- **Microsoft.AspNetCore.OpenApi** (9.0.9) - OpenAPI support

## 🌐 CORS

CORS is configured to allow all origins, methods, and headers for Power Automate integration.

## 📝 Notes

- All endpoints return JSON with `Success`, `Data`, and optional `CsvOutput` fields
- Date formats use MM/dd/yyyy for consistency
- File parsing handles headers automatically
- Error responses include descriptive error messages

## 🤝 Contributing

When adding new endpoints:
1. Update this README with the new endpoint documentation
2. Update the CHANGELOG.md with version information
3. Use appropriate `.WithTags()` for organization in Swagger
4. Add `.WithSummary()` and `.WithDescription()` for documentation

## 📄 License

This project is licensed under the GNU General Public License v3.0 (GPL-3.0).
See the LICENSE file for full terms: https://www.gnu.org/licenses/gpl-3.0.html
