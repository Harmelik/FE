using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Xml.Linq;

namespace FE.Editor.ConfigExporter
{
    public sealed class WorkbookData
    {
        public string FilePath { get; }
        public string FileName { get; }
        public IReadOnlyList<SheetData> Sheets { get; }

        public WorkbookData(string filePath, string fileName, IReadOnlyList<SheetData> sheets)
        {
            FilePath = filePath;
            FileName = fileName;
            Sheets = sheets;
        }
    }

    public sealed class SheetData
    {
        public string Name { get; }
        public IReadOnlyList<SheetRow> Rows { get; }

        public SheetData(string name, IReadOnlyList<SheetRow> rows)
        {
            Name = name;
            Rows = rows;
        }
    }

    public sealed class SheetRow
    {
        public int RowNumber { get; }
        public IReadOnlyDictionary<int, string> Cells { get; }
        public int MaxColIndex { get; }

        public SheetRow(int rowNumber, Dictionary<int, string> cells, int maxColIndex)
        {
            RowNumber = rowNumber;
            Cells = cells;
            MaxColIndex = maxColIndex;
        }

        public string GetCell(int colIndex)
        {
            if (Cells != null && Cells.TryGetValue(colIndex, out string value))
            {
                return value ?? string.Empty;
            }

            return string.Empty;
        }
    }

    /// <summary>
    /// Zero-dependency OpenXML (.xlsx) workbook reader built on ZipArchive + XDocument.
    /// Copies the source file into memory with FileShare.ReadWrite so files open in Excel/WPS can still be read.
    /// </summary>
    public static class OpenXmlWorkbookReader
    {
        private static readonly XNamespace NsMain = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        private static readonly XNamespace NsRel = "http://schemas.openxmlformats.org/package/2006/relationships";
        private static readonly XNamespace NsDocRel = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";

        public static WorkbookData ReadWorkbook(string filePath)
        {
            if (string.IsNullOrWhiteSpace(filePath))
            {
                throw new ArgumentException("Workbook file path cannot be empty.", nameof(filePath));
            }

            byte[] buffer;
            using (FileStream fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                buffer = new byte[fs.Length];
                int offset = 0;
                while (offset < buffer.Length)
                {
                    int read = fs.Read(buffer, offset, buffer.Length - offset);
                    if (read <= 0)
                    {
                        break;
                    }

                    offset += read;
                }
            }

            using (MemoryStream ms = new MemoryStream(buffer))
            using (ZipArchive archive = new ZipArchive(ms, ZipArchiveMode.Read))
            {
                Dictionary<string, ZipArchiveEntry> entryMap = new Dictionary<string, ZipArchiveEntry>(StringComparer.OrdinalIgnoreCase);
                foreach (ZipArchiveEntry entry in archive.Entries)
                {
                    string normalized = NormalizeZipPath(entry.FullName);
                    entryMap[normalized] = entry;
                }

                List<string> sharedStrings = ReadSharedStrings(entryMap);
                Dictionary<string, string> relTargets = ReadWorkbookRelationships(entryMap);

                if (!entryMap.TryGetValue("xl/workbook.xml", out ZipArchiveEntry wbEntry))
                {
                    throw new InvalidDataException("Invalid .xlsx file (missing xl/workbook.xml): " + filePath);
                }

                XDocument wbDoc = LoadXml(wbEntry);
                List<SheetData> sheets = new List<SheetData>();

                XElement sheetsEl = wbDoc.Root?.Element(NsMain + "sheets");
                if (sheetsEl != null)
                {
                    foreach (XElement sheetEl in sheetsEl.Elements(NsMain + "sheet"))
                    {
                        string sheetName = (string)sheetEl.Attribute("name") ?? string.Empty;
                        string rId = (string)sheetEl.Attribute(NsDocRel + "id") ?? string.Empty;

                        if (string.IsNullOrEmpty(rId) || !relTargets.TryGetValue(rId, out string targetPath))
                        {
                            throw new InvalidDataException("Missing relationship target '" + rId + "' for sheet '" + sheetName + "' in " + filePath);
                        }

                        if (!entryMap.TryGetValue(targetPath, out ZipArchiveEntry sheetEntry))
                        {
                            throw new InvalidDataException("Missing worksheet XML entry '" + targetPath + "' for sheet '" + sheetName + "' in " + filePath);
                        }

                        sheets.Add(ReadWorksheet(sheetName, sheetEntry, sharedStrings));
                    }
                }

                return new WorkbookData(filePath, Path.GetFileName(filePath), sheets);
            }
        }

        public static string ColumnIndexToLetters(int colIndex0)
        {
            if (colIndex0 < 0)
            {
                return "?";
            }

            StringBuilder sb = new StringBuilder();
            int n = colIndex0;
            while (n >= 0)
            {
                int rem = n % 26;
                sb.Insert(0, (char)('A' + rem));
                n = n / 26 - 1;
            }

            return sb.ToString();
        }

        public static int ParseColumnIndexFromCellRef(string cellRef)
        {
            if (string.IsNullOrWhiteSpace(cellRef))
            {
                return -1;
            }

            int result = 0;
            bool hasLetters = false;
            for (int i = 0; i < cellRef.Length; i++)
            {
                char c = cellRef[i];
                if (c >= 'A' && c <= 'Z')
                {
                    hasLetters = true;
                    result = result * 26 + (c - 'A' + 1);
                }
                else if (c >= 'a' && c <= 'z')
                {
                    hasLetters = true;
                    result = result * 26 + (c - 'a' + 1);
                }
                else
                {
                    break;
                }
            }

            return hasLetters ? result - 1 : -1;
        }

        private static List<string> ReadSharedStrings(Dictionary<string, ZipArchiveEntry> entryMap)
        {
            List<string> list = new List<string>();
            if (!entryMap.TryGetValue("xl/sharedStrings.xml", out ZipArchiveEntry sstEntry))
            {
                return list;
            }

            XDocument doc = LoadXml(sstEntry);
            if (doc.Root == null)
            {
                return list;
            }

            foreach (XElement si in doc.Root.Elements(NsMain + "si"))
            {
                list.Add(ConcatTextDescendants(si));
            }

            return list;
        }

        private static Dictionary<string, string> ReadWorkbookRelationships(Dictionary<string, ZipArchiveEntry> entryMap)
        {
            Dictionary<string, string> map = new Dictionary<string, string>(StringComparer.Ordinal);
            if (!entryMap.TryGetValue("xl/_rels/workbook.xml.rels", out ZipArchiveEntry relsEntry))
            {
                return map;
            }

            XDocument doc = LoadXml(relsEntry);
            if (doc.Root == null)
            {
                return map;
            }

            foreach (XElement rel in doc.Root.Elements(NsRel + "Relationship"))
            {
                string id = (string)rel.Attribute("Id");
                string target = (string)rel.Attribute("Target");
                if (string.IsNullOrEmpty(id) || string.IsNullOrEmpty(target))
                {
                    continue;
                }

                map[id] = ResolveWorkbookTarget(target);
            }

            return map;
        }

        private static SheetData ReadWorksheet(string sheetName, ZipArchiveEntry sheetEntry, List<string> sharedStrings)
        {
            XDocument doc = LoadXml(sheetEntry);
            List<SheetRow> rows = new List<SheetRow>();
            XElement sheetDataEl = doc.Root?.Element(NsMain + "sheetData");
            if (sheetDataEl == null)
            {
                return new SheetData(sheetName, rows);
            }

            int lastRowNum = 0;
            foreach (XElement rowEl in sheetDataEl.Elements(NsMain + "row"))
            {
                int rowNum = lastRowNum + 1;
                string rAttr = (string)rowEl.Attribute("r");
                if (!string.IsNullOrEmpty(rAttr) && int.TryParse(rAttr, NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsedRow))
                {
                    rowNum = parsedRow;
                }

                lastRowNum = rowNum;

                Dictionary<int, string> cells = new Dictionary<int, string>();
                int maxCol = -1;
                int sequentialCol = 0;

                foreach (XElement cEl in rowEl.Elements(NsMain + "c"))
                {
                    string coord = (string)cEl.Attribute("r");
                    int colIndex = !string.IsNullOrEmpty(coord)
                        ? ParseColumnIndexFromCellRef(coord)
                        : sequentialCol;
                    if (colIndex < 0)
                    {
                        colIndex = sequentialCol;
                    }

                    sequentialCol = colIndex + 1;
                    string cellText = ReadCellValue(cEl, sharedStrings);
                    cells[colIndex] = cellText;
                    if (colIndex > maxCol)
                    {
                        maxCol = colIndex;
                    }
                }

                rows.Add(new SheetRow(rowNum, cells, maxCol));
            }

            return new SheetData(sheetName, rows);
        }

        private static string ReadCellValue(XElement cEl, List<string> sharedStrings)
        {
            string cellType = (string)cEl.Attribute("t") ?? string.Empty;
            if (cellType == "inlineStr")
            {
                XElement isEl = cEl.Element(NsMain + "is");
                return isEl != null ? ConcatTextDescendants(isEl) : string.Empty;
            }

            XElement vEl = cEl.Element(NsMain + "v");
            if (vEl == null)
            {
                return string.Empty;
            }

            string raw = vEl.Value ?? string.Empty;
            switch (cellType)
            {
                case "s":
                    if (int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out int sstIndex) &&
                        sstIndex >= 0 && sstIndex < sharedStrings.Count)
                    {
                        return sharedStrings[sstIndex];
                    }

                    throw new InvalidDataException("SharedString index out of range: '" + raw + "'");
                case "b":
                    return (raw == "1" || raw.Equals("true", StringComparison.OrdinalIgnoreCase)) ? "true" : "false";
                case "str":
                case "e":
                default:
                    return raw;
            }
        }

        private static string ConcatTextDescendants(XElement parent)
        {
            StringBuilder sb = new StringBuilder();
            foreach (XElement tEl in parent.Descendants(NsMain + "t"))
            {
                sb.Append(tEl.Value);
            }

            return sb.ToString();
        }

        private static XDocument LoadXml(ZipArchiveEntry entry)
        {
            using (Stream s = entry.Open())
            {
                return XDocument.Load(s);
            }
        }

        private static string ResolveWorkbookTarget(string target)
        {
            string cleaned = target.Replace('\\', '/').Trim();
            if (cleaned.StartsWith("/"))
            {
                return NormalizeZipPath(cleaned.TrimStart('/'));
            }

            return NormalizeZipPath("xl/" + cleaned);
        }

        private static string NormalizeZipPath(string path)
        {
            string[] parts = path.Replace('\\', '/').Split(new[] { '/' }, StringSplitOptions.RemoveEmptyEntries);
            List<string> stack = new List<string>(parts.Length);
            for (int i = 0; i < parts.Length; i++)
            {
                string part = parts[i];
                if (part == ".")
                {
                    continue;
                }

                if (part == "..")
                {
                    if (stack.Count > 0)
                    {
                        stack.RemoveAt(stack.Count - 1);
                    }

                    continue;
                }

                stack.Add(part);
            }

            return string.Join("/", stack);
        }
    }
}
