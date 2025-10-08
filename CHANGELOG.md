# Changelog

All notable changes to the CSV Processor API will be documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.0.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [1.0.0] - 2025-10-08

### Added
- **CSV Conversion**
  - `POST /api/csv/to-json` - Convert CSV to JSON format

- **Data Ingestion**
  - `POST /api/csv/add-date-from-filename` - Extract date from filename (MMDDYYYY or YYYYMMDD) and add as first column in MM/dd/yyyy format
  - `POST /api/csv/append` - Append new CSV rows to existing CSV data

- **Data Cleaning**
  - `POST /api/csv/clean` - Clean and normalize CSV data with operations: trim, removeEmptyRows, uppercase, lowercase

- **Power Query Operations**
  - `POST /api/csv/power-query-pizza-rolls` - Power Query-like transformations including:
    - Select specific columns
    - Rename columns
    - Change column types (text, number, int, date)
    - Add calculated columns with conditional logic
    - Multiply/Add/Subtract/Divide operations between columns
    - Remove top/bottom rows

- **CSV Operations**
  - `POST /api/csv/transform` - Transform CSV columns with mappings and type conversions
  - `POST /api/csv/filter` - Filter CSV rows based on multiple conditions
  - `POST /api/csv/aggregate` - Group by columns and apply aggregations (SUM, COUNT, AVG, MIN, MAX, CONCAT)
  - `POST /api/csv/merge` - Merge/Join two CSV files on key columns (INNER or LEFT join)
  - `POST /api/csv/split` - Split CSV into batches

- **Infrastructure**
  - Swagger UI at root (`/`)
  - OpenAPI specification at `/swagger/v1/swagger.json`
  - CORS enabled for all origins (Power Automate support)
  - Organized endpoints with tags for better Swagger categorization

### Technical Details
- Built with .NET 9.0
- Uses CsvHelper 30.0.1 for CSV parsing
- Swashbuckle.AspNetCore 6.5.0 for API documentation
- Minimal API architecture
- All endpoints return consistent JSON format with Success/Error fields

---

## How to Use This Changelog

### When Adding New Features
```markdown
### Added
- `POST /api/csv/new-endpoint` - Description of what it does
```

### When Modifying Features
```markdown
### Changed
- `POST /api/csv/existing-endpoint` - Now supports additional parameter X
```

### When Fixing Bugs
```markdown
### Fixed
- Fixed date parsing issue in add-date-from-filename endpoint
- Resolved null reference in append operation
```

### When Removing Features
```markdown
### Removed
- Removed deprecated endpoint `/api/csv/old-endpoint`
```

### Version Numbering Guide
- **Major (X.0.0)**: Breaking changes, major rewrites
- **Minor (1.X.0)**: New features, backward compatible
- **Patch (1.0.X)**: Bug fixes, small improvements

---

## Template for New Versions

```markdown
## [X.X.X] - YYYY-MM-DD

### Added
- New feature descriptions

### Changed
- Modified feature descriptions

### Fixed
- Bug fix descriptions

### Removed
- Removed feature descriptions
```
