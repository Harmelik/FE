using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security;
using System.Text;

namespace FE.Editor.ConfigExporter
{
    public sealed class ConfigExportResult
    {
        public bool Success => Errors.Count == 0;
        public int WorkbookCount { get; set; }
        public int EnumCount { get; set; }
        public int SheetCount { get; set; }
        public int TotalRowCount { get; set; }
        public bool CsFileChanged { get; set; }
        public List<string> Errors { get; } = new List<string>();
        public List<string> Warnings { get; } = new List<string>();
        public List<string> WrittenJsonPaths { get; } = new List<string>();
        public string WrittenCsPath { get; set; } = string.Empty;
    }

    /// <summary>
    /// Validates DesignData/*.xlsx workbooks and exports clean JSON tables + a single strongly-typed C# config file.
    /// Zero UnityEngine/UnityEditor dependencies so it can be run both inside Unity Editor and offline via dotnet.
    /// </summary>
    public static class ExcelConfigExporter
    {
        private static readonly HashSet<string> CSharpKeywords = new HashSet<string>(StringComparer.Ordinal)
        {
            "abstract", "as", "base", "bool", "break", "byte", "case", "catch", "char", "checked",
            "class", "const", "continue", "decimal", "default", "delegate", "do", "double", "else",
            "enum", "event", "explicit", "extern", "false", "finally", "fixed", "float", "for",
            "foreach", "goto", "if", "implicit", "in", "int", "interface", "internal", "is", "lock",
            "long", "namespace", "new", "null", "object", "operator", "out", "override", "params",
            "private", "protected", "public", "readonly", "ref", "return", "sbyte", "sealed", "short",
            "sizeof", "stackalloc", "static", "string", "struct", "switch", "this", "throw", "true",
            "try", "typeof", "uint", "ulong", "unchecked", "unsafe", "ushort", "using", "virtual",
            "void", "volatile", "while"
        };

        private enum ValueKind
        {
            Int,
            Float,
            Bool,
            String,
            Enum,
            Ref
        }

        private sealed class ScalarTypeSpec
        {
            public ValueKind Kind { get; set; }
            public string EnumName { get; set; }
            public string RefSheetName { get; set; }
        }

        private sealed class ColumnTypeSpec
        {
            public bool IsArray { get; set; }
            public bool IsMap { get; set; }
            public ScalarTypeSpec Scalar { get; set; }
            public ScalarTypeSpec MapKey { get; set; }
            public ScalarTypeSpec MapValue { get; set; }
        }

        private sealed class EnumMemberDef
        {
            public int Value { get; set; }
            public string EnglishName { get; set; }
            public string ChineseName { get; set; }
        }

        private sealed class EnumDef
        {
            public string Name { get; set; }
            public string SourceFile { get; set; }
            public List<EnumMemberDef> Members { get; } = new List<EnumMemberDef>();
            public Dictionary<string, EnumMemberDef> ByEnglish { get; } = new Dictionary<string, EnumMemberDef>(StringComparer.OrdinalIgnoreCase);
            public Dictionary<string, EnumMemberDef> ByChinese { get; } = new Dictionary<string, EnumMemberDef>(StringComparer.Ordinal);
            public Dictionary<int, EnumMemberDef> ByValue { get; } = new Dictionary<int, EnumMemberDef>();
        }

        private sealed class ColumnDef
        {
            public int ColIndex { get; set; }
            public string ColLetters { get; set; }
            public string RawType { get; set; }
            public string FieldName { get; set; }
            public string PropertyName { get; set; }
            public string ChineseComment { get; set; }
            public ColumnTypeSpec TypeSpec { get; set; }
        }

        private sealed class TableRowData
        {
            public int RowNumber { get; set; }
            public int Id { get; set; }
            public Dictionary<string, object> Values { get; } = new Dictionary<string, object>(StringComparer.Ordinal);
        }

        private sealed class TableDef
        {
            public string SheetName { get; set; }
            public string ClassName { get; set; }
            public string SourceFile { get; set; }
            public List<ColumnDef> Columns { get; } = new List<ColumnDef>();
            public List<TableRowData> Rows { get; } = new List<TableRowData>();
            public HashSet<int> IdSet { get; } = new HashSet<int>();
        }

        private sealed class PendingForeignKeyCheck
        {
            public string FileName { get; set; }
            public string SheetName { get; set; }
            public int RowNumber { get; set; }
            public string ColLetters { get; set; }
            public string FieldName { get; set; }
            public string TargetSheetName { get; set; }
            public int TargetId { get; set; }
        }

        public static ConfigExportResult ExportAll(string designDataDir, string jsonOutDir, string csOutPath)
        {
            ConfigExportResult result = new ConfigExportResult();

            if (string.IsNullOrWhiteSpace(designDataDir) || !Directory.Exists(designDataDir))
            {
                result.Errors.Add("DesignData directory does not exist: " + (designDataDir ?? "<null>"));
                return result;
            }

            if (string.IsNullOrWhiteSpace(jsonOutDir))
            {
                result.Errors.Add("JSON output directory path cannot be empty.");
                return result;
            }

            if (string.IsNullOrWhiteSpace(csOutPath))
            {
                result.Errors.Add("Generated C# file path cannot be empty.");
                return result;
            }

            string[] allFiles = Directory.GetFiles(designDataDir, "*.xlsx", SearchOption.TopDirectoryOnly);
            List<string> workbookPaths = new List<string>();
            for (int i = 0; i < allFiles.Length; i++)
            {
                string fileName = Path.GetFileName(allFiles[i]);
                if (fileName.StartsWith("~$", StringComparison.Ordinal) || fileName.StartsWith(".", StringComparison.Ordinal))
                {
                    continue;
                }

                workbookPaths.Add(allFiles[i]);
            }

            workbookPaths.Sort(StringComparer.OrdinalIgnoreCase);
            if (workbookPaths.Count == 0)
            {
                result.Errors.Add("No .xlsx files found in: " + designDataDir);
                return result;
            }

            List<WorkbookData> workbooks = new List<WorkbookData>(workbookPaths.Count);
            for (int i = 0; i < workbookPaths.Count; i++)
            {
                try
                {
                    workbooks.Add(OpenXmlWorkbookReader.ReadWorkbook(workbookPaths[i]));
                }
                catch (Exception ex)
                {
                    result.Errors.Add("[" + Path.GetFileName(workbookPaths[i]) + "] Failed to read workbook: " + ex.Message);
                }
            }

            if (result.Errors.Count > 0)
            {
                return result;
            }

            result.WorkbookCount = workbooks.Count;

            // Pass 1: Collect ~Enum sheets across all workbooks.
            Dictionary<string, EnumDef> enumDefs = new Dictionary<string, EnumDef>(StringComparer.Ordinal);
            List<EnumDef> enumList = new List<EnumDef>();

            for (int w = 0; w < workbooks.Count; w++)
            {
                WorkbookData wb = workbooks[w];
                for (int s = 0; s < wb.Sheets.Count; s++)
                {
                    SheetData sheet = wb.Sheets[s];
                    string trimmedName = (sheet.Name ?? string.Empty).Trim();
                    if (!trimmedName.StartsWith("~", StringComparison.Ordinal))
                    {
                        continue;
                    }

                    ParseEnumSheet(wb.FileName, sheet, trimmedName, enumDefs, enumList, result.Errors);
                }
            }

            // Pass 2: Collect normal data sheets (skip # and ~ sheets).
            Dictionary<string, TableDef> tableDefs = new Dictionary<string, TableDef>(StringComparer.Ordinal);
            List<TableDef> tableList = new List<TableDef>();
            List<PendingForeignKeyCheck> fkChecks = new List<PendingForeignKeyCheck>();
            List<Tuple<string, string, string>> targetSheetSchemaRefs = new List<Tuple<string, string, string>>();

            for (int w = 0; w < workbooks.Count; w++)
            {
                WorkbookData wb = workbooks[w];
                for (int s = 0; s < wb.Sheets.Count; s++)
                {
                    SheetData sheet = wb.Sheets[s];
                    string sheetName = (sheet.Name ?? string.Empty).Trim();
                    if (string.IsNullOrEmpty(sheetName) ||
                        sheetName.StartsWith("#", StringComparison.Ordinal) ||
                        sheetName.StartsWith("~", StringComparison.Ordinal))
                    {
                        continue;
                    }

                    ParseDataSheet(
                        wb.FileName,
                        sheet,
                        sheetName,
                        enumDefs,
                        tableDefs,
                        tableList,
                        fkChecks,
                        targetSheetSchemaRefs,
                        result.Errors);
                }
            }

            if (tableList.Count == 0 && result.Errors.Count == 0)
            {
                result.Errors.Add("No exportable data sheets found across workbooks.");
            }

            // Pass 3: Validate ref:<Sheet> schema targets and foreign key values.
            for (int i = 0; i < targetSheetSchemaRefs.Count; i++)
            {
                Tuple<string, string, string> schemaRef = targetSheetSchemaRefs[i];
                if (!tableDefs.ContainsKey(schemaRef.Item3))
                {
                    result.Errors.Add(schemaRef.Item1 + " Unknown foreign-key target sheet 'ref:" + schemaRef.Item3 + "' on field '" + schemaRef.Item2 + "'.");
                }
            }

            for (int i = 0; i < fkChecks.Count; i++)
            {
                PendingForeignKeyCheck fk = fkChecks[i];
                if (!tableDefs.TryGetValue(fk.TargetSheetName, out TableDef targetTable))
                {
                    continue; // Already reported via targetSheetSchemaRefs.
                }

                if (!targetTable.IdSet.Contains(fk.TargetId))
                {
                    result.Errors.Add(FormatCellLoc(fk.FileName, fk.SheetName, fk.RowNumber, fk.ColLetters, fk.FieldName) +
                        " Foreign key id=" + fk.TargetId + " does not exist in sheet '" + fk.TargetSheetName + "'.");
                }
            }

            if (result.Errors.Count > 0)
            {
                return result;
            }

            // Sort deterministically by sheet/enum name for stable codegen.
            enumList.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.Ordinal));
            tableList.Sort((a, b) => string.Compare(a.SheetName, b.SheetName, StringComparison.Ordinal));

            // Warn if unknown .json files already sit in jsonOutDir.
            if (Directory.Exists(jsonOutDir))
            {
                HashSet<string> expectedJsonNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < tableList.Count; i++)
                {
                    expectedJsonNames.Add(tableList[i].SheetName + ".json");
                }

                string[] existingJsons = Directory.GetFiles(jsonOutDir, "*.json", SearchOption.TopDirectoryOnly);
                for (int i = 0; i < existingJsons.Length; i++)
                {
                    string existingName = Path.GetFileName(existingJsons[i]);
                    if (!expectedJsonNames.Contains(existingName))
                    {
                        result.Warnings.Add("Unknown JSON file present in output directory (left untouched): " + existingName);
                    }
                }
            }
            else
            {
                Directory.CreateDirectory(jsonOutDir);
            }

            UTF8Encoding utf8NoBom = new UTF8Encoding(false);
            int totalRows = 0;

            for (int i = 0; i < tableList.Count; i++)
            {
                TableDef table = tableList[i];
                totalRows += table.Rows.Count;
                string jsonPath = Path.Combine(jsonOutDir, table.SheetName + ".json");
                string jsonContent = BuildTableJson(table);
                WriteFileIfChanged(jsonPath, jsonContent, utf8NoBom);
                result.WrittenJsonPaths.Add(jsonPath);
            }

            string csDir = Path.GetDirectoryName(csOutPath);
            if (!string.IsNullOrEmpty(csDir) && !Directory.Exists(csDir))
            {
                Directory.CreateDirectory(csDir);
            }

            string csContent = BuildGeneratedCSharp(enumList, tableList);
            result.CsFileChanged = WriteFileIfChanged(csOutPath, csContent, utf8NoBom);
            result.WrittenCsPath = csOutPath;
            result.EnumCount = enumList.Count;
            result.SheetCount = tableList.Count;
            result.TotalRowCount = totalRows;

            return result;
        }

        private static void ParseEnumSheet(
            string fileName,
            SheetData sheet,
            string rawSheetName,
            Dictionary<string, EnumDef> enumDefs,
            List<EnumDef> enumList,
            List<string> errors)
        {
            string enumName = rawSheetName.Substring(1).Trim();
            if (!IsValidCSharpIdentifier(enumName))
            {
                errors.Add("[" + fileName + " / " + rawSheetName + "] Invalid enum name '" + enumName + "'. Must be a valid C# identifier.");
                return;
            }

            if (enumDefs.ContainsKey(enumName))
            {
                errors.Add("[" + fileName + " / " + rawSheetName + "] Duplicate enum name '" + enumName + "' (already defined in '" + enumDefs[enumName].SourceFile + "').");
                return;
            }

            EnumDef def = new EnumDef
            {
                Name = enumName,
                SourceFile = fileName
            };

            int nextAutoValue = 1;

            for (int r = 0; r < sheet.Rows.Count; r++)
            {
                SheetRow row = sheet.Rows[r];
                string c0 = row.GetCell(0).Trim();
                string c1 = row.GetCell(1).Trim();
                string c2 = row.GetCell(2).Trim();

                if (string.IsNullOrEmpty(c0) && string.IsNullOrEmpty(c1) && string.IsNullOrEmpty(c2))
                {
                    continue;
                }

                if (c0.StartsWith("#", StringComparison.Ordinal))
                {
                    continue;
                }

                int enumVal;
                string enName;
                string cnName;

                if (TryParseStrictInt(c0, out int explicitVal))
                {
                    enumVal = explicitVal;
                    enName = c1;
                    cnName = c2;
                    if (enumVal >= nextAutoValue)
                    {
                        nextAutoValue = enumVal + 1;
                    }
                }
                else
                {
                    // Support 2-column enums: EnglishName | ChineseName
                    if (!string.IsNullOrEmpty(c2))
                    {
                        errors.Add("[" + fileName + " / " + rawSheetName + " / Row " + row.RowNumber + "] Expected integer in column A for 3-column enum row, found '" + c0 + "'.");
                        continue;
                    }

                    enumVal = nextAutoValue++;
                    enName = c0;
                    cnName = c1;
                }

                if (!IsValidCSharpIdentifier(enName))
                {
                    errors.Add("[" + fileName + " / " + rawSheetName + " / Row " + row.RowNumber + "] Invalid enum member English name '" + enName + "'.");
                    continue;
                }

                if (string.IsNullOrEmpty(cnName))
                {
                    errors.Add("[" + fileName + " / " + rawSheetName + " / Row " + row.RowNumber + "] Missing Chinese display name for enum member '" + enName + "'.");
                    continue;
                }

                if (def.ByValue.ContainsKey(enumVal))
                {
                    errors.Add("[" + fileName + " / " + rawSheetName + " / Row " + row.RowNumber + "] Duplicate enum integer value " + enumVal + ".");
                    continue;
                }

                if (def.ByEnglish.ContainsKey(enName))
                {
                    errors.Add("[" + fileName + " / " + rawSheetName + " / Row " + row.RowNumber + "] Duplicate enum English name '" + enName + "'.");
                    continue;
                }

                if (def.ByChinese.ContainsKey(cnName))
                {
                    errors.Add("[" + fileName + " / " + rawSheetName + " / Row " + row.RowNumber + "] Duplicate enum Chinese name '" + cnName + "'.");
                    continue;
                }

                EnumMemberDef member = new EnumMemberDef
                {
                    Value = enumVal,
                    EnglishName = enName,
                    ChineseName = cnName
                };

                def.Members.Add(member);
                def.ByValue[enumVal] = member;
                def.ByEnglish[enName] = member;
                def.ByChinese[cnName] = member;
            }

            if (def.Members.Count == 0)
            {
                errors.Add("[" + fileName + " / " + rawSheetName + "] Enum sheet contains no members.");
                return;
            }

            enumDefs[enumName] = def;
            enumList.Add(def);
        }

        private static void ParseDataSheet(
            string fileName,
            SheetData sheet,
            string sheetName,
            Dictionary<string, EnumDef> enumDefs,
            Dictionary<string, TableDef> tableDefs,
            List<TableDef> tableList,
            List<PendingForeignKeyCheck> fkChecks,
            List<Tuple<string, string, string>> targetSheetSchemaRefs,
            List<string> errors)
        {
            if (!IsValidCSharpIdentifier(sheetName))
            {
                errors.Add("[" + fileName + " / " + sheetName + "] Sheet name must be a valid C# identifier.");
                return;
            }

            if (tableDefs.ContainsKey(sheetName))
            {
                errors.Add("[" + fileName + " / " + sheetName + "] Duplicate sheet name '" + sheetName + "' (already defined in '" + tableDefs[sheetName].SourceFile + "').");
                return;
            }

            SheetRow row1 = FindRowByNumber(sheet.Rows, 1);
            SheetRow row2 = FindRowByNumber(sheet.Rows, 2);
            SheetRow row3 = FindRowByNumber(sheet.Rows, 3);

            if (row1 == null || row2 == null || row3 == null)
            {
                errors.Add("[" + fileName + " / " + sheetName + "] Data sheet must have a 3-row header (Row 1: Type, Row 2: FieldName, Row 3: ChineseComment).");
                return;
            }

            int maxHeaderCol = Math.Max(row1.MaxColIndex, row2.MaxColIndex);
            if (maxHeaderCol < 0)
            {
                errors.Add("[" + fileName + " / " + sheetName + "] Header rows are empty.");
                return;
            }

            TableDef table = new TableDef
            {
                SheetName = sheetName,
                ClassName = ToPascalCase(sheetName) + "Config",
                SourceFile = fileName
            };

            HashSet<string> usedFieldNames = new HashSet<string>(StringComparer.Ordinal);
            HashSet<string> usedPropertyNames = new HashSet<string>(StringComparer.Ordinal);
            bool colErrors = false;

            for (int col = 0; col <= maxHeaderCol; col++)
            {
                string rawType = row1.GetCell(col).Trim();
                string rawField = row2.GetCell(col).Trim();
                string cnComment = row3.GetCell(col).Trim();
                string colLetters = OpenXmlWorkbookReader.ColumnIndexToLetters(col);

                // Ignore designer note/comment columns whose type or English field header is empty or #-prefixed.
                if (string.IsNullOrEmpty(rawType) || rawType.StartsWith("#", StringComparison.Ordinal) ||
                    string.IsNullOrEmpty(rawField) || rawField.StartsWith("#", StringComparison.Ordinal))
                {
                    continue;
                }

                if (!IsValidCSharpIdentifier(rawField))
                {
                    errors.Add("[" + fileName + " / " + sheetName + " / Row 2 / Col " + colLetters + "] Invalid field identifier '" + rawField + "'.");
                    colErrors = true;
                    continue;
                }

                if (!usedFieldNames.Add(rawField))
                {
                    errors.Add("[" + fileName + " / " + sheetName + " / Row 2 / Col " + colLetters + "] Duplicate field name '" + rawField + "'.");
                    colErrors = true;
                    continue;
                }

                string propName = ToPascalCase(rawField);
                if (!usedPropertyNames.Add(propName))
                {
                    errors.Add("[" + fileName + " / " + sheetName + " / Row 2 / Col " + colLetters + "] Field '" + rawField + "' collides with another C# property named '" + propName + "'.");
                    colErrors = true;
                    continue;
                }

                if (!TryParseColumnType(rawType, enumDefs, out ColumnTypeSpec typeSpec, out string typeError))
                {
                    errors.Add("[" + fileName + " / " + sheetName + " / Row 1 / Col " + colLetters + "(" + rawField + ")] " + typeError);
                    colErrors = true;
                    continue;
                }

                CollectSchemaTargetRefs(fileName, sheetName, colLetters, rawField, typeSpec, targetSheetSchemaRefs);

                table.Columns.Add(new ColumnDef
                {
                    ColIndex = col,
                    ColLetters = colLetters,
                    RawType = rawType,
                    FieldName = rawField,
                    PropertyName = propName,
                    ChineseComment = cnComment,
                    TypeSpec = typeSpec
                });
            }

            if (table.Columns.Count == 0)
            {
                errors.Add("[" + fileName + " / " + sheetName + "] No exportable columns found in header.");
                return;
            }

            ColumnDef firstCol = table.Columns[0];
            if (firstCol.ColIndex != 0 ||
                !firstCol.FieldName.Equals("id", StringComparison.OrdinalIgnoreCase) ||
                firstCol.TypeSpec.IsArray ||
                firstCol.TypeSpec.IsMap ||
                firstCol.TypeSpec.Scalar.Kind != ValueKind.Int)
            {
                errors.Add("[" + fileName + " / " + sheetName + "] Column A must be named 'id' with type 'int'.");
                return;
            }

            if (colErrors)
            {
                return;
            }

            for (int r = 0; r < sheet.Rows.Count; r++)
            {
                SheetRow row = sheet.Rows[r];
                if (row.RowNumber < 4)
                {
                    continue;
                }

                string col0Raw = row.GetCell(0).Trim();
                if (string.IsNullOrEmpty(col0Raw) || col0Raw.StartsWith("#", StringComparison.Ordinal))
                {
                    continue;
                }

                TableRowData rowData = new TableRowData
                {
                    RowNumber = row.RowNumber
                };

                bool rowOk = true;
                for (int c = 0; c < table.Columns.Count; c++)
                {
                    ColumnDef colDef = table.Columns[c];
                    string rawCell = row.GetCell(colDef.ColIndex);
                    string loc = FormatCellLoc(fileName, sheetName, row.RowNumber, colDef.ColLetters, colDef.FieldName);

                    if (!TryParseCellValue(
                            rawCell,
                            colDef,
                            enumDefs,
                            row.RowNumber,
                            fileName,
                            sheetName,
                            fkChecks,
                            out object parsedValue,
                            out string parseError))
                    {
                        errors.Add(loc + " " + parseError);
                        rowOk = false;
                        continue;
                    }

                    rowData.Values[colDef.FieldName] = parsedValue;
                    if (c == 0)
                    {
                        rowData.Id = (int)parsedValue;
                    }
                }

                if (!rowOk)
                {
                    continue;
                }

                if (!table.IdSet.Add(rowData.Id))
                {
                    errors.Add(FormatCellLoc(fileName, sheetName, row.RowNumber, firstCol.ColLetters, firstCol.FieldName) +
                        " Duplicate id " + rowData.Id + " in sheet '" + sheetName + "'.");
                    continue;
                }

                table.Rows.Add(rowData);
            }

            tableDefs[sheetName] = table;
            tableList.Add(table);
        }

        private static SheetRow FindRowByNumber(IReadOnlyList<SheetRow> rows, int rowNumber)
        {
            for (int i = 0; i < rows.Count; i++)
            {
                if (rows[i].RowNumber == rowNumber)
                {
                    return rows[i];
                }
            }

            return null;
        }

        private static void CollectSchemaTargetRefs(
            string fileName,
            string sheetName,
            string colLetters,
            string fieldName,
            ColumnTypeSpec typeSpec,
            List<Tuple<string, string, string>> targetSheetSchemaRefs)
        {
            string prefix = "[" + fileName + " / " + sheetName + " / Row 1 / Col " + colLetters + "]";
            if (typeSpec.IsMap)
            {
                if (typeSpec.MapKey.Kind == ValueKind.Ref)
                {
                    targetSheetSchemaRefs.Add(Tuple.Create(prefix, fieldName, typeSpec.MapKey.RefSheetName));
                }

                if (typeSpec.MapValue.Kind == ValueKind.Ref)
                {
                    targetSheetSchemaRefs.Add(Tuple.Create(prefix, fieldName, typeSpec.MapValue.RefSheetName));
                }
            }
            else if (typeSpec.Scalar.Kind == ValueKind.Ref)
            {
                targetSheetSchemaRefs.Add(Tuple.Create(prefix, fieldName, typeSpec.Scalar.RefSheetName));
            }
        }

        private static bool TryParseColumnType(
            string rawType,
            Dictionary<string, EnumDef> enumDefs,
            out ColumnTypeSpec spec,
            out string error)
        {
            spec = null;
            error = null;
            string t = rawType.Trim();

            if (t.StartsWith("map<", StringComparison.OrdinalIgnoreCase) && t.EndsWith(">", StringComparison.Ordinal))
            {
                string inner = t.Substring(4, t.Length - 5).Trim();
                int commaIdx = inner.IndexOf(',');
                if (commaIdx <= 0 || commaIdx >= inner.Length - 1 || inner.IndexOf(',', commaIdx + 1) >= 0)
                {
                    error = "Invalid map type syntax '" + rawType + "'. Expected map<K,V>.";
                    return false;
                }

                string keyRaw = inner.Substring(0, commaIdx).Trim();
                string valRaw = inner.Substring(commaIdx + 1).Trim();

                if (!TryParseScalarType(keyRaw, enumDefs, out ScalarTypeSpec keySpec, out string keyErr))
                {
                    error = "Invalid map key type in '" + rawType + "': " + keyErr;
                    return false;
                }

                if (keySpec.Kind == ValueKind.Float || keySpec.Kind == ValueKind.Bool)
                {
                    error = "Map key type '" + keyRaw + "' is not supported (use int, string, enum, or ref:<Sheet>).";
                    return false;
                }

                if (!TryParseScalarType(valRaw, enumDefs, out ScalarTypeSpec valSpec, out string valErr))
                {
                    error = "Invalid map value type in '" + rawType + "': " + valErr;
                    return false;
                }

                spec = new ColumnTypeSpec
                {
                    IsMap = true,
                    MapKey = keySpec,
                    MapValue = valSpec
                };
                return true;
            }

            if (t.EndsWith("[]", StringComparison.Ordinal))
            {
                string elemRaw = t.Substring(0, t.Length - 2).Trim();
                if (!TryParseScalarType(elemRaw, enumDefs, out ScalarTypeSpec elemSpec, out string elemErr))
                {
                    error = "Invalid array element type in '" + rawType + "': " + elemErr;
                    return false;
                }

                spec = new ColumnTypeSpec
                {
                    IsArray = true,
                    Scalar = elemSpec
                };
                return true;
            }

            if (!TryParseScalarType(t, enumDefs, out ScalarTypeSpec scalarSpec, out string scalarErr))
            {
                error = scalarErr;
                return false;
            }

            spec = new ColumnTypeSpec
            {
                Scalar = scalarSpec
            };
            return true;
        }

        private static bool TryParseScalarType(
            string raw,
            Dictionary<string, EnumDef> enumDefs,
            out ScalarTypeSpec spec,
            out string error)
        {
            spec = null;
            error = null;
            string t = raw.Trim();

            if (t.Equals("int", StringComparison.OrdinalIgnoreCase))
            {
                spec = new ScalarTypeSpec { Kind = ValueKind.Int };
                return true;
            }

            if (t.Equals("float", StringComparison.OrdinalIgnoreCase))
            {
                spec = new ScalarTypeSpec { Kind = ValueKind.Float };
                return true;
            }

            if (t.Equals("bool", StringComparison.OrdinalIgnoreCase))
            {
                spec = new ScalarTypeSpec { Kind = ValueKind.Bool };
                return true;
            }

            if (t.Equals("string", StringComparison.OrdinalIgnoreCase))
            {
                spec = new ScalarTypeSpec { Kind = ValueKind.String };
                return true;
            }

            if (t.StartsWith("ref:", StringComparison.OrdinalIgnoreCase))
            {
                string targetSheet = t.Substring(4).Trim();
                if (!IsValidCSharpIdentifier(targetSheet))
                {
                    error = "Invalid foreign-key target sheet name in '" + raw + "'.";
                    return false;
                }

                spec = new ScalarTypeSpec { Kind = ValueKind.Ref, RefSheetName = targetSheet };
                return true;
            }

            if (enumDefs.ContainsKey(t))
            {
                spec = new ScalarTypeSpec { Kind = ValueKind.Enum, EnumName = t };
                return true;
            }

            error = "Unknown type '" + raw + "'. Supported: int, float, bool, string, ref:<Sheet>, <Enum>, T[], map<K,V>.";
            return false;
        }

        private static bool TryParseCellValue(
            string rawCell,
            ColumnDef colDef,
            Dictionary<string, EnumDef> enumDefs,
            int rowNumber,
            string fileName,
            string sheetName,
            List<PendingForeignKeyCheck> fkChecks,
            out object value,
            out string error)
        {
            value = null;
            error = null;
            ColumnTypeSpec typeSpec = colDef.TypeSpec;

            if (typeSpec.IsArray)
            {
                List<object> list = new List<object>();
                string trimmed = (rawCell ?? string.Empty).Trim();
                if (string.IsNullOrEmpty(trimmed))
                {
                    value = list;
                    return true;
                }

                string[] parts = trimmed.Split('|');
                for (int i = 0; i < parts.Length; i++)
                {
                    string part = parts[i].Trim();
                    if (string.IsNullOrEmpty(part))
                    {
                        error = "Empty array element at index " + i + " in '" + rawCell + "'.";
                        return false;
                    }

                    if (!TryParseScalarValue(
                            part,
                            typeSpec.Scalar,
                            enumDefs,
                            false,
                            rowNumber,
                            fileName,
                            sheetName,
                            colDef,
                            fkChecks,
                            out object elemVal,
                            out error))
                    {
                        return false;
                    }

                    list.Add(elemVal);
                }

                value = list;
                return true;
            }

            if (typeSpec.IsMap)
            {
                List<KeyValuePair<string, object>> entries = new List<KeyValuePair<string, object>>();
                HashSet<string> seenKeys = new HashSet<string>(StringComparer.Ordinal);
                string trimmed = (rawCell ?? string.Empty).Trim();
                if (string.IsNullOrEmpty(trimmed))
                {
                    value = entries;
                    return true;
                }

                string[] pairs = trimmed.Split('|');
                for (int i = 0; i < pairs.Length; i++)
                {
                    string pair = pairs[i].Trim();
                    if (string.IsNullOrEmpty(pair))
                    {
                        error = "Empty map entry at index " + i + " in '" + rawCell + "'.";
                        return false;
                    }

                    int colonIdx = pair.IndexOf(':');
                    if (colonIdx <= 0 || colonIdx >= pair.Length - 1)
                    {
                        error = "Invalid map entry '" + pair + "'. Expected 'key:value'.";
                        return false;
                    }

                    string rawKey = pair.Substring(0, colonIdx).Trim();
                    string rawVal = pair.Substring(colonIdx + 1).Trim();

                    if (!TryParseScalarValue(
                            rawKey,
                            typeSpec.MapKey,
                            enumDefs,
                            false,
                            rowNumber,
                            fileName,
                            sheetName,
                            colDef,
                            fkChecks,
                            out object parsedKeyObj,
                            out error))
                    {
                        error = "Map key error: " + error;
                        return false;
                    }

                    string jsonKey = parsedKeyObj is int intKey
                        ? intKey.ToString(CultureInfo.InvariantCulture)
                        : (string)parsedKeyObj;

                    if (!seenKeys.Add(jsonKey))
                    {
                        error = "Duplicate map key '" + jsonKey + "' in cell '" + rawCell + "'.";
                        return false;
                    }

                    if (!TryParseScalarValue(
                            rawVal,
                            typeSpec.MapValue,
                            enumDefs,
                            false,
                            rowNumber,
                            fileName,
                            sheetName,
                            colDef,
                            fkChecks,
                            out object parsedValObj,
                            out error))
                    {
                        error = "Map value error for key '" + rawKey + "': " + error;
                        return false;
                    }

                    entries.Add(new KeyValuePair<string, object>(jsonKey, parsedValObj));
                }

                value = entries;
                return true;
            }

            return TryParseScalarValue(
                rawCell,
                typeSpec.Scalar,
                enumDefs,
                true,
                rowNumber,
                fileName,
                sheetName,
                colDef,
                fkChecks,
                out value,
                out error);
        }

        private static bool TryParseScalarValue(
            string raw,
            ScalarTypeSpec scalar,
            Dictionary<string, EnumDef> enumDefs,
            bool allowEmptyDefault,
            int rowNumber,
            string fileName,
            string sheetName,
            ColumnDef colDef,
            List<PendingForeignKeyCheck> fkChecks,
            out object value,
            out string error)
        {
            value = null;
            error = null;
            string trimmed = (raw ?? string.Empty).Trim();

            switch (scalar.Kind)
            {
                case ValueKind.Int:
                    if (string.IsNullOrEmpty(trimmed))
                    {
                        value = 0;
                        return true;
                    }

                    if (TryParseStrictInt(trimmed, out int intVal))
                    {
                        value = intVal;
                        return true;
                    }

                    error = "Invalid int value '" + trimmed + "'.";
                    return false;

                case ValueKind.Float:
                    if (string.IsNullOrEmpty(trimmed))
                    {
                        value = 0f;
                        return true;
                    }

                    if (float.TryParse(trimmed, NumberStyles.Float, CultureInfo.InvariantCulture, out float floatVal))
                    {
                        value = floatVal;
                        return true;
                    }

                    error = "Invalid float value '" + trimmed + "'.";
                    return false;

                case ValueKind.Bool:
                    if (string.IsNullOrEmpty(trimmed))
                    {
                        value = false;
                        return true;
                    }

                    if (trimmed.Equals("true", StringComparison.OrdinalIgnoreCase) || trimmed == "1" ||
                        trimmed.Equals("yes", StringComparison.OrdinalIgnoreCase) || trimmed == "是")
                    {
                        value = true;
                        return true;
                    }

                    if (trimmed.Equals("false", StringComparison.OrdinalIgnoreCase) || trimmed == "0" ||
                        trimmed.Equals("no", StringComparison.OrdinalIgnoreCase) || trimmed == "否")
                    {
                        value = false;
                        return true;
                    }

                    error = "Invalid bool value '" + trimmed + "'. Accepted: true/false, 1/0, yes/no, 是/否.";
                    return false;

                case ValueKind.String:
                    value = raw ?? string.Empty;
                    return true;

                case ValueKind.Enum:
                    if (string.IsNullOrEmpty(trimmed))
                    {
                        error = "Missing required enum value for '" + scalar.EnumName + "'.";
                        return false;
                    }

                    EnumDef enumDef = enumDefs[scalar.EnumName];
                    if (enumDef.ByEnglish.TryGetValue(trimmed, out EnumMemberDef byEn))
                    {
                        value = byEn.EnglishName;
                        return true;
                    }

                    if (enumDef.ByChinese.TryGetValue(trimmed, out EnumMemberDef byCn))
                    {
                        value = byCn.EnglishName;
                        return true;
                    }

                    if (TryParseStrictInt(trimmed, out int enumInt) &&
                        enumDef.ByValue.TryGetValue(enumInt, out EnumMemberDef byNum))
                    {
                        value = byNum.EnglishName;
                        return true;
                    }

                    error = "Invalid value '" + trimmed + "' for enum '" + scalar.EnumName + "'.";
                    return false;

                case ValueKind.Ref:
                    if (string.IsNullOrEmpty(trimmed))
                    {
                        if (!allowEmptyDefault)
                        {
                            error = "Missing foreign-key id for 'ref:" + scalar.RefSheetName + "'.";
                            return false;
                        }

                        value = 0;
                        return true;
                    }

                    if (!TryParseStrictInt(trimmed, out int refId))
                    {
                        error = "Invalid foreign-key int id '" + trimmed + "' for 'ref:" + scalar.RefSheetName + "'.";
                        return false;
                    }

                    if (refId != 0)
                    {
                        fkChecks.Add(new PendingForeignKeyCheck
                        {
                            FileName = fileName,
                            SheetName = sheetName,
                            RowNumber = rowNumber,
                            ColLetters = colDef.ColLetters,
                            FieldName = colDef.FieldName,
                            TargetSheetName = scalar.RefSheetName,
                            TargetId = refId
                        });
                    }

                    value = refId;
                    return true;

                default:
                    error = "Unsupported scalar kind: " + scalar.Kind;
                    return false;
            }
        }

        private static bool TryParseStrictInt(string s, out int result)
        {
            if (int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out result))
            {
                return true;
            }

            // Excel occasionally stores integers as "1.0"
            if (decimal.TryParse(s, NumberStyles.Number, CultureInfo.InvariantCulture, out decimal dec) &&
                decimal.Truncate(dec) == dec &&
                dec >= int.MinValue &&
                dec <= int.MaxValue)
            {
                result = (int)dec;
                return true;
            }

            result = 0;
            return false;
        }

        private static string FormatCellLoc(string fileName, string sheetName, int rowNumber, string colLetters, string fieldName)
        {
            return "[" + fileName + " / " + sheetName + " / Row " + rowNumber + " / Col " + colLetters + "(" + fieldName + ")]";
        }

        private static string BuildTableJson(TableDef table)
        {
            StringBuilder sb = new StringBuilder();
            sb.Append("[\n");
            for (int r = 0; r < table.Rows.Count; r++)
            {
                TableRowData row = table.Rows[r];
                sb.Append("  {\n");
                for (int c = 0; c < table.Columns.Count; c++)
                {
                    ColumnDef col = table.Columns[c];
                    object val = row.Values[col.FieldName];
                    sb.Append("    ");
                    AppendJsonString(sb, col.FieldName);
                    sb.Append(": ");
                    AppendJsonValue(sb, val, "    ");
                    if (c < table.Columns.Count - 1)
                    {
                        sb.Append(',');
                    }

                    sb.Append('\n');
                }

                sb.Append("  }");
                if (r < table.Rows.Count - 1)
                {
                    sb.Append(',');
                }

                sb.Append('\n');
            }

            sb.Append("]\n");
            return sb.ToString();
        }

        private static void AppendJsonValue(StringBuilder sb, object val, string indent)
        {
            if (val == null)
            {
                sb.Append("null");
                return;
            }

            if (val is int i)
            {
                sb.Append(i.ToString(CultureInfo.InvariantCulture));
                return;
            }

            if (val is float f)
            {
                sb.Append(f.ToString("R", CultureInfo.InvariantCulture));
                return;
            }

            if (val is bool b)
            {
                sb.Append(b ? "true" : "false");
                return;
            }

            if (val is string s)
            {
                AppendJsonString(sb, s);
                return;
            }

            if (val is List<object> list)
            {
                if (list.Count == 0)
                {
                    sb.Append("[]");
                    return;
                }

                sb.Append('[');
                for (int idx = 0; idx < list.Count; idx++)
                {
                    if (idx > 0)
                    {
                        sb.Append(", ");
                    }

                    AppendJsonValue(sb, list[idx], indent);
                }

                sb.Append(']');
                return;
            }

            if (val is List<KeyValuePair<string, object>> mapEntries)
            {
                if (mapEntries.Count == 0)
                {
                    sb.Append("{}");
                    return;
                }

                sb.Append('{');
                for (int idx = 0; idx < mapEntries.Count; idx++)
                {
                    if (idx > 0)
                    {
                        sb.Append(", ");
                    }

                    AppendJsonString(sb, mapEntries[idx].Key);
                    sb.Append(": ");
                    AppendJsonValue(sb, mapEntries[idx].Value, indent);
                }

                sb.Append('}');
                return;
            }

            AppendJsonString(sb, val.ToString() ?? string.Empty);
        }

        private static void AppendJsonString(StringBuilder sb, string value)
        {
            sb.Append('"');
            if (!string.IsNullOrEmpty(value))
            {
                for (int i = 0; i < value.Length; i++)
                {
                    char c = value[i];
                    switch (c)
                    {
                        case '"':
                            sb.Append("\\\"");
                            break;
                        case '\\':
                            sb.Append("\\\\");
                            break;
                        case '\b':
                            sb.Append("\\b");
                            break;
                        case '\f':
                            sb.Append("\\f");
                            break;
                        case '\n':
                            sb.Append("\\n");
                            break;
                        case '\r':
                            sb.Append("\\r");
                            break;
                        case '\t':
                            sb.Append("\\t");
                            break;
                        default:
                            if (c < ' ')
                            {
                                sb.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                            }
                            else
                            {
                                sb.Append(c);
                            }

                            break;
                    }
                }
            }

            sb.Append('"');
        }

        private static string BuildGeneratedCSharp(List<EnumDef> enumList, List<TableDef> tableList)
        {
            StringBuilder sb = new StringBuilder();
            sb.Append("// <auto-generated>\n");
            sb.Append("// Generated by FE.Editor.ConfigExporter.ExcelConfigExporter from DesignData/*.xlsx.\n");
            sb.Append("// Do not edit this file manually.\n");
            sb.Append("// </auto-generated>\n\n");
            sb.Append("using System;\n");
            sb.Append("using System.Collections.Generic;\n\n");
            sb.Append("namespace FE.Core.Config\n");
            sb.Append("{\n");

            // 1. Enums
            for (int e = 0; e < enumList.Count; e++)
            {
                EnumDef enumDef = enumList[e];
                sb.Append("    public enum ").Append(enumDef.Name).Append('\n');
                sb.Append("    {\n");
                for (int m = 0; m < enumDef.Members.Count; m++)
                {
                    EnumMemberDef member = enumDef.Members[m];
                    sb.Append("        /// <summary>").Append(EscapeXml(member.ChineseName)).Append("</summary>\n");
                    sb.Append("        ").Append(member.EnglishName).Append(" = ").Append(member.Value.ToString(CultureInfo.InvariantCulture));
                    if (m < enumDef.Members.Count - 1)
                    {
                        sb.Append(',');
                    }

                    sb.Append('\n');
                }

                sb.Append("    }\n\n");
            }

            // 2. Enum extensions + parsers
            sb.Append("    public static class ConfigEnumExtensions\n");
            sb.Append("    {\n");
            for (int e = 0; e < enumList.Count; e++)
            {
                EnumDef enumDef = enumList[e];
                sb.Append("        public static string GetDisplayName(this ").Append(enumDef.Name).Append(" value)\n");
                sb.Append("        {\n");
                sb.Append("            switch (value)\n");
                sb.Append("            {\n");
                for (int m = 0; m < enumDef.Members.Count; m++)
                {
                    EnumMemberDef member = enumDef.Members[m];
                    sb.Append("                case ").Append(enumDef.Name).Append('.').Append(member.EnglishName)
                        .Append(": return ").Append(QuoteCsString(member.ChineseName)).Append(";\n");
                }

                sb.Append("                default: return value.ToString();\n");
                sb.Append("            }\n");
                sb.Append("        }\n\n");

                sb.Append("        internal static ").Append(enumDef.Name).Append(" Parse").Append(enumDef.Name).Append("(string raw)\n");
                sb.Append("        {\n");
                sb.Append("            if (string.IsNullOrWhiteSpace(raw))\n");
                sb.Append("            {\n");
                sb.Append("                throw new FormatException(\"Empty value for enum ").Append(enumDef.Name).Append(".\");\n");
                sb.Append("            }\n\n");
                sb.Append("            string trimmed = raw.Trim();\n");
                sb.Append("            switch (trimmed)\n");
                sb.Append("            {\n");
                for (int m = 0; m < enumDef.Members.Count; m++)
                {
                    EnumMemberDef member = enumDef.Members[m];
                    sb.Append("                case ").Append(QuoteCsString(member.EnglishName)).Append(":\n");
                    sb.Append("                case ").Append(QuoteCsString(member.ChineseName)).Append(":\n");
                    sb.Append("                case ").Append(QuoteCsString(member.Value.ToString(CultureInfo.InvariantCulture))).Append(":\n");
                    sb.Append("                    return ").Append(enumDef.Name).Append('.').Append(member.EnglishName).Append(";\n");
                }

                sb.Append("            }\n\n");
                sb.Append("            if (Enum.TryParse<").Append(enumDef.Name).Append(">(trimmed, true, out ").Append(enumDef.Name).Append(" parsed))\n");
                sb.Append("            {\n");
                sb.Append("                return parsed;\n");
                sb.Append("            }\n\n");
                sb.Append("            throw new FormatException(\"Unknown ").Append(enumDef.Name).Append(" value: '\" + raw + \"'.\");\n");
                sb.Append("        }\n\n");
            }

            sb.Append("    }\n\n");

            // 3. Row config classes
            for (int t = 0; t < tableList.Count; t++)
            {
                TableDef table = tableList[t];
                sb.Append("    public sealed class ").Append(table.ClassName).Append('\n');
                sb.Append("    {\n");

                for (int c = 0; c < table.Columns.Count; c++)
                {
                    ColumnDef col = table.Columns[c];
                    if (!string.IsNullOrEmpty(col.ChineseComment))
                    {
                        sb.Append("        /// <summary>").Append(EscapeXml(col.ChineseComment)).Append("</summary>\n");
                    }

                    sb.Append("        public ").Append(GetCSharpTypeName(col.TypeSpec)).Append(' ').Append(col.PropertyName).Append(" { get; }\n");
                }

                sb.Append('\n');
                sb.Append("        public ").Append(table.ClassName).Append("(\n");
                for (int c = 0; c < table.Columns.Count; c++)
                {
                    ColumnDef col = table.Columns[c];
                    string paramName = ToCamelParamName(col.FieldName);
                    sb.Append("            ").Append(GetCSharpTypeName(col.TypeSpec)).Append(' ').Append(paramName);
                    if (c < table.Columns.Count - 1)
                    {
                        sb.Append(',');
                    }

                    sb.Append('\n');
                }

                sb.Append("        )\n");
                sb.Append("        {\n");
                for (int c = 0; c < table.Columns.Count; c++)
                {
                    ColumnDef col = table.Columns[c];
                    string paramName = ToCamelParamName(col.FieldName);
                    sb.Append("            ").Append(col.PropertyName).Append(" = ").Append(paramName).Append(";\n");
                }

                sb.Append("        }\n\n");

                sb.Append("        internal static ").Append(table.ClassName).Append(" FromJson(Dictionary<string, object> row)\n");
                sb.Append("        {\n");
                sb.Append("            return new ").Append(table.ClassName).Append("(\n");
                for (int c = 0; c < table.Columns.Count; c++)
                {
                    ColumnDef col = table.Columns[c];
                    sb.Append("                ").Append(GetFromJsonExpression(col.FieldName, col.TypeSpec));
                    if (c < table.Columns.Count - 1)
                    {
                        sb.Append(',');
                    }

                    sb.Append('\n');
                }

                sb.Append("            );\n");
                sb.Append("        }\n");
                sb.Append("    }\n\n");
            }

            // 4. Unified Config entry point
            sb.Append("    public static class Config\n");
            sb.Append("    {\n");
            sb.Append("        public static bool IsLoaded { get; private set; }\n\n");
            sb.Append("        public static readonly string[] TableNames = new string[]\n");
            sb.Append("        {\n");
            for (int t = 0; t < tableList.Count; t++)
            {
                sb.Append("            ").Append(QuoteCsString(tableList[t].SheetName));
                if (t < tableList.Count - 1)
                {
                    sb.Append(',');
                }

                sb.Append('\n');
            }

            sb.Append("        };\n\n");

            for (int t = 0; t < tableList.Count; t++)
            {
                TableDef table = tableList[t];
                sb.Append("        public static ConfigTable<").Append(table.ClassName).Append("> ").Append(table.SheetName)
                    .Append(" { get; private set; } = ConfigTable<").Append(table.ClassName).Append(">.Empty;\n");
            }

            sb.Append('\n');
            sb.Append("        public static void LoadAll(Func<string, string> jsonProvider)\n");
            sb.Append("        {\n");
            sb.Append("            if (jsonProvider == null)\n");
            sb.Append("            {\n");
            sb.Append("                throw new ArgumentNullException(nameof(jsonProvider));\n");
            sb.Append("            }\n\n");

            for (int t = 0; t < tableList.Count; t++)
            {
                TableDef table = tableList[t];
                sb.Append("            ").Append(table.SheetName)
                    .Append(" = LoadTable(jsonProvider(").Append(QuoteCsString(table.SheetName)).Append("), ")
                    .Append(table.ClassName).Append(".FromJson, row => row.").Append(table.Columns[0].PropertyName).Append(");\n");
            }

            sb.Append("            IsLoaded = true;\n");
            sb.Append("        }\n\n");

            sb.Append("        public static void Clear()\n");
            sb.Append("        {\n");
            for (int t = 0; t < tableList.Count; t++)
            {
                TableDef table = tableList[t];
                sb.Append("            ").Append(table.SheetName).Append(" = ConfigTable<").Append(table.ClassName).Append(">.Empty;\n");
            }

            sb.Append("            IsLoaded = false;\n");
            sb.Append("        }\n\n");

            sb.Append("        private static ConfigTable<T> LoadTable<T>(string json, Func<Dictionary<string, object>, T> factory, Func<T, int> idSelector)\n");
            sb.Append("        {\n");
            sb.Append("            List<Dictionary<string, object>> rawRows = ConfigJsonReader.ParseRowArray(json);\n");
            sb.Append("            List<T> list = new List<T>(rawRows.Count);\n");
            sb.Append("            Dictionary<int, T> map = new Dictionary<int, T>(rawRows.Count);\n");
            sb.Append("            for (int i = 0; i < rawRows.Count; i++)\n");
            sb.Append("            {\n");
            sb.Append("                T item = factory(rawRows[i]);\n");
            sb.Append("                list.Add(item);\n");
            sb.Append("                map[idSelector(item)] = item;\n");
            sb.Append("            }\n\n");
            sb.Append("            return new ConfigTable<T>(list, map);\n");
            sb.Append("        }\n");
            sb.Append("    }\n");
            sb.Append("}\n");

            return sb.ToString();
        }

        private static string GetCSharpTypeName(ColumnTypeSpec spec)
        {
            if (spec.IsArray)
            {
                return "IReadOnlyList<" + GetScalarCSharpTypeName(spec.Scalar) + ">";
            }

            if (spec.IsMap)
            {
                return "IReadOnlyDictionary<" + GetScalarCSharpTypeName(spec.MapKey) + ", " + GetScalarCSharpTypeName(spec.MapValue) + ">";
            }

            return GetScalarCSharpTypeName(spec.Scalar);
        }

        private static string GetScalarCSharpTypeName(ScalarTypeSpec scalar)
        {
            switch (scalar.Kind)
            {
                case ValueKind.Int:
                case ValueKind.Ref:
                    return "int";
                case ValueKind.Float:
                    return "float";
                case ValueKind.Bool:
                    return "bool";
                case ValueKind.String:
                    return "string";
                case ValueKind.Enum:
                    return scalar.EnumName;
                default:
                    throw new InvalidOperationException("Unsupported scalar kind: " + scalar.Kind);
            }
        }

        private static string GetFromJsonExpression(string fieldName, ColumnTypeSpec spec)
        {
            string quotedField = QuoteCsString(fieldName);
            if (spec.IsArray)
            {
                return "ConfigJsonReader.ReadArray(row, " + quotedField + ", " + GetObjectConverterLambda(spec.Scalar) + ")";
            }

            if (spec.IsMap)
            {
                return "ConfigJsonReader.ReadMap(row, " + quotedField + ", " + GetStringKeyParserLambda(spec.MapKey) + ", " + GetObjectConverterLambda(spec.MapValue) + ")";
            }

            switch (spec.Scalar.Kind)
            {
                case ValueKind.Int:
                case ValueKind.Ref:
                    return "ConfigJsonReader.ReadInt(row, " + quotedField + ")";
                case ValueKind.Float:
                    return "ConfigJsonReader.ReadFloat(row, " + quotedField + ")";
                case ValueKind.Bool:
                    return "ConfigJsonReader.ReadBool(row, " + quotedField + ")";
                case ValueKind.String:
                    return "ConfigJsonReader.ReadString(row, " + quotedField + ")";
                case ValueKind.Enum:
                    return "ConfigJsonReader.ReadEnum(row, " + quotedField + ", ConfigEnumExtensions.Parse" + spec.Scalar.EnumName + ")";
                default:
                    throw new InvalidOperationException("Unsupported scalar kind: " + spec.Scalar.Kind);
            }
        }

        private static string GetObjectConverterLambda(ScalarTypeSpec scalar)
        {
            switch (scalar.Kind)
            {
                case ValueKind.Int:
                case ValueKind.Ref:
                    return "ConfigJsonReader.ToInt";
                case ValueKind.Float:
                    return "ConfigJsonReader.ToFloat";
                case ValueKind.Bool:
                    return "ConfigJsonReader.ToBool";
                case ValueKind.String:
                    return "ConfigJsonReader.ToStringValue";
                case ValueKind.Enum:
                    return "v => ConfigEnumExtensions.Parse" + scalar.EnumName + "(ConfigJsonReader.ToStringValue(v))";
                default:
                    throw new InvalidOperationException("Unsupported scalar kind: " + scalar.Kind);
            }
        }

        private static string GetStringKeyParserLambda(ScalarTypeSpec scalar)
        {
            switch (scalar.Kind)
            {
                case ValueKind.Int:
                case ValueKind.Ref:
                    return "k => int.Parse(k, System.Globalization.CultureInfo.InvariantCulture)";
                case ValueKind.String:
                    return "k => k";
                case ValueKind.Enum:
                    return "ConfigEnumExtensions.Parse" + scalar.EnumName;
                default:
                    throw new InvalidOperationException("Unsupported map key kind: " + scalar.Kind);
            }
        }

        private static bool WriteFileIfChanged(string path, string content, Encoding encoding)
        {
            if (File.Exists(path))
            {
                string existing = File.ReadAllText(path, encoding);
                if (string.Equals(existing, content, StringComparison.Ordinal))
                {
                    return false;
                }
            }

            File.WriteAllText(path, content, encoding);
            return true;
        }

        private static bool IsValidCSharpIdentifier(string s)
        {
            if (string.IsNullOrEmpty(s) || CSharpKeywords.Contains(s))
            {
                return false;
            }

            char first = s[0];
            if (!((first >= 'A' && first <= 'Z') || (first >= 'a' && first <= 'z') || first == '_'))
            {
                return false;
            }

            for (int i = 1; i < s.Length; i++)
            {
                char c = s[i];
                if (!((c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '_'))
                {
                    return false;
                }
            }

            return true;
        }

        private static string ToPascalCase(string identifier)
        {
            if (string.IsNullOrEmpty(identifier))
            {
                return identifier;
            }

            if (identifier.IndexOf('_') < 0)
            {
                return char.ToUpperInvariant(identifier[0]) + identifier.Substring(1);
            }

            string[] parts = identifier.Split(new[] { '_' }, StringSplitOptions.RemoveEmptyEntries);
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < parts.Length; i++)
            {
                string p = parts[i];
                sb.Append(char.ToUpperInvariant(p[0])).Append(p.Substring(1));
            }

            return sb.ToString();
        }

        private static string ToCamelParamName(string fieldName)
        {
            string baseName = char.ToLowerInvariant(fieldName[0]) + fieldName.Substring(1);
            if (CSharpKeywords.Contains(baseName))
            {
                return "@" + baseName;
            }

            return baseName;
        }

        private static string EscapeXml(string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return string.Empty;
            }

            return SecurityElement.Escape(text)
                .Replace("\r\n", " ")
                .Replace("\n", " ")
                .Replace("\r", " ");
        }

        private static string QuoteCsString(string text)
        {
            StringBuilder sb = new StringBuilder();
            AppendJsonString(sb, text ?? string.Empty);
            return sb.ToString();
        }
    }
}
