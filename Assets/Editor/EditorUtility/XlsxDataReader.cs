using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Xml;
using System.Xml.Linq;

namespace GameEditor.Utility
{
    public static class XlsxDataReader
    {
        private const int MaxColumnCount = 16384;
        private static readonly XNamespace Spreadsheet = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        private static readonly XNamespace DocumentRelationships = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
        private static readonly XNamespace PackageRelationships = "http://schemas.openxmlformats.org/package/2006/relationships";

        public static IEnumerable<string[]> ReadRows(string path, string sheetName = null)
        {
            using var file = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var archive = new ZipArchive(file, ZipArchiveMode.Read);

            var sheetPath = FindSheetPath(archive, sheetName);
            var strings = ReadSharedStrings(archive);
            using var stream = GetEntry(archive, sheetPath).Open();
            using var reader = XmlReader.Create(stream);
            while (reader.ReadToFollowing("row", Spreadsheet.NamespaceName))
            {
                XElement row;
                using (var subtree = reader.ReadSubtree())
                {
                    row = XElement.Load(subtree);
                }

                var values = new List<string>();
                var nextColumn = 0;
                foreach (var cell in row.Elements(Spreadsheet + "c"))
                {
                    var column = GetColumnIndex((string)cell.Attribute("r"), nextColumn);
                    while (values.Count <= column)
                    {
                        values.Add(string.Empty);
                    }
                    values[column] = ReadCell(cell, strings);
                    nextColumn = column + 1;
                }

                yield return values.ToArray();
            }
        }

        private static string FindSheetPath(ZipArchive archive, string sheetName)
        {
            var sheet = FindSheet(archive, sheetName);
            var relationshipId = (string)sheet.Attribute(DocumentRelationships + "id");
            var relationships = ReadXml(GetEntry(archive, "xl/_rels/workbook.xml.rels"));
            foreach (var relationship in relationships.Descendants(PackageRelationships + "Relationship"))
            {
                var id = (string)relationship.Attribute("Id");
                if (id != relationshipId)
                {
                    continue;
                }

                var target = (string)relationship.Attribute("Target");
                if (string.IsNullOrEmpty(target))
                {
                    break;
                }

                return target[0] == '/' ? target.Substring(1) : "xl/" + target;
            }

            var name = (string)sheet.Attribute("name");
            throw new InvalidDataException($"工作表「{name}」缺少文件引用。");
        }

        private static XElement FindSheet(ZipArchive archive, string sheetName)
        {
            var workbook = ReadXml(GetEntry(archive, "xl/workbook.xml"));
            var useFirstSheet = string.IsNullOrEmpty(sheetName);
            foreach (var sheet in workbook.Descendants(Spreadsheet + "sheet"))
            {
                var name = (string)sheet.Attribute("name");
                if (useFirstSheet || string.Equals(name, sheetName, StringComparison.OrdinalIgnoreCase))
                {
                    return sheet;
                }
            }

            throw new InvalidDataException(useFirstSheet ? "工作簿没有工作表。" : $"找不到工作表「{sheetName}」。");
        }

        private static string[] ReadSharedStrings(ZipArchive archive)
        {
            var entry = archive.GetEntry("xl/sharedStrings.xml");
            if (entry == null)
            {
                return Array.Empty<string>();
            }

            var sharedStrings = ReadXml(entry);
            return sharedStrings.Descendants(Spreadsheet + "si").Select(ReadText).ToArray();
        }

        private static ZipArchiveEntry GetEntry(ZipArchive archive, string path) =>
            archive.GetEntry(path) ?? throw new InvalidDataException($"工作簿缺少 {path}。");

        private static XDocument ReadXml(ZipArchiveEntry entry)
        {
            using (var stream = entry.Open())
            {
                return XDocument.Load(stream);
            }
        }

        private static int GetColumnIndex(string address, int fallback)
        {
            if (string.IsNullOrEmpty(address))
            {
                return fallback;
            }

            var index = 0;
            foreach (var character in address)
            {
                if (character < 'A' || character > 'Z')
                {
                    break;
                }
                index = index * 26 + character - 'A' + 1;
                if (index > MaxColumnCount)
                {
                    throw new InvalidDataException($"无效的单元格地址：{address}。");
                }
            }
            return index == 0 ? fallback : index - 1;
        }

        private static string ReadCell(XElement cell, string[] strings)
        {
            var value = (string)cell.Element(Spreadsheet + "v") ?? string.Empty;
            switch ((string)cell.Attribute("t"))
            {
                case "s":
                    return
                        int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var index)
                        && index >= 0
                        && index < strings.Length
                        ? strings[index]
                        : string.Empty;
                case "inlineStr":
                    return ReadText(cell);
                default:
                    return value;
            }
        }

        private static string ReadText(XElement element) =>
            string.Concat(element.Descendants(Spreadsheet + "t").Select(text => text.Value));
    }
}
