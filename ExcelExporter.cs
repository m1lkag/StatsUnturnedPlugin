using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using PlayerStatistics.Models;

namespace PlayerStatistics.Services
{
    /// <summary>
    /// Dependency-free .xlsx writer (raw OpenXML inside a ZIP). No external NuGet packages required.
    /// </summary>
    public static class ExcelExporter
    {
        // Style indexes (see styles.xml below)
        private const int StyleDefault = 0;
        private const int StyleHeader = 1;
        private const int StyleDate = 2;

        private sealed class Sheet
        {
            public string Name = "";
            public List<object[]> Rows = new List<object[]>();
            public bool AutoFilter;
        }

        public static void Export(List<(PlayerStats Stats, long PlaytimeSeconds)> rows, string path)
        {
            var sheets = new List<Sheet>();

            // ---------- Sheet 1: main statistics ----------
            var main = new Sheet { Name = "Statistics", AutoFilter = true };
            main.Rows.Add(new object[]
            {
                "SteamID", "Name", "First join", "Last seen", "Sessions", "Playtime (h)",
                "Player kills", "Zombie kills", "Mega zombie kills", "Animal kills",
                "Deaths", "K/D", "Headshots", "Shots fired", "Shots hit", "Accuracy %",
                "Items found", "Resources gathered", "Fish caught", "Plants harvested", "Items crafted"
            });

            foreach (var (s, playtime) in rows.OrderByDescending(x => x.Stats.KillsPlayers))
            {
                var kd = s.Deaths == 0 ? s.KillsPlayers : Math.Round((double)s.KillsPlayers / s.Deaths, 2);
                var acc = s.ShotsFired == 0 ? 0 : Math.Round(100.0 * s.ShotsHit / s.ShotsFired, 1);

                main.Rows.Add(new object[]
                {
                    s.SteamId.ToString(), s.Name, s.FirstJoinUtc.ToLocalTime(), s.LastSeenUtc.ToLocalTime(),
                    s.Sessions, Math.Round(playtime / 3600.0, 2),
                    s.KillsPlayers, s.KillsZombies, s.KillsMegaZombies, s.KillsAnimals,
                    s.Deaths, kd, s.Headshots, s.ShotsFired, s.ShotsHit, acc,
                    s.FoundItems, s.FoundResources, s.FoundFish, s.FoundPlants, s.Crafts
                });
            }
            sheets.Add(main);

            // ---------- Sheet 2: death causes ----------
            var deaths = new Sheet { Name = "Death causes" };
            deaths.Rows.Add(new object[] { "SteamID", "Name", "Cause", "Count" });
            foreach (var (s, _) in rows)
                foreach (var kv in s.DeathCauses.OrderByDescending(k => k.Value))
                    deaths.Rows.Add(new object[] { s.SteamId.ToString(), s.Name, kv.Key, kv.Value });
            sheets.Add(deaths);

            // ---------- Sheet 3: other counters ----------
            var other = new Sheet { Name = "Other" };
            other.Rows.Add(new object[] { "SteamID", "Name", "Stat", "Value" });
            foreach (var (s, _) in rows)
                foreach (var kv in s.OtherStats)
                    other.Rows.Add(new object[] { s.SteamId.ToString(), s.Name, kv.Key, kv.Value });
            sheets.Add(other);

            Write(sheets, path);
        }

        // ------------------------------------------------------------------

        private static void Write(List<Sheet> sheets, string path)
        {
            var utf8 = new UTF8Encoding(false);
            using var fs = new FileStream(path, FileMode.Create, FileAccess.Write);
            using var zip = new ZipArchive(fs, ZipArchiveMode.Create);

            void Add(string name, string content)
            {
                var entry = zip.CreateEntry(name, CompressionLevel.Optimal);
                using var w = new StreamWriter(entry.Open(), utf8);
                w.Write(content);
            }

            // [Content_Types].xml
            var ct = new StringBuilder();
            ct.Append("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>");
            ct.Append("<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\">");
            ct.Append("<Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/>");
            ct.Append("<Default Extension=\"xml\" ContentType=\"application/xml\"/>");
            ct.Append("<Override PartName=\"/xl/workbook.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml\"/>");
            ct.Append("<Override PartName=\"/xl/styles.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml\"/>");
            for (var i = 0; i < sheets.Count; i++)
                ct.Append($"<Override PartName=\"/xl/worksheets/sheet{i + 1}.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml\"/>");
            ct.Append("</Types>");
            Add("[Content_Types].xml", ct.ToString());

            // _rels/.rels
            Add("_rels/.rels",
                "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
                "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">" +
                "<Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument\" Target=\"xl/workbook.xml\"/>" +
                "</Relationships>");

            // xl/workbook.xml
            var wb = new StringBuilder();
            wb.Append("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>");
            wb.Append("<workbook xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\"><sheets>");
            for (var i = 0; i < sheets.Count; i++)
                wb.Append($"<sheet name=\"{Esc(sheets[i].Name)}\" sheetId=\"{i + 1}\" r:id=\"rId{i + 1}\"/>");
            wb.Append("</sheets></workbook>");
            Add("xl/workbook.xml", wb.ToString());

            // xl/_rels/workbook.xml.rels
            var rels = new StringBuilder();
            rels.Append("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>");
            rels.Append("<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">");
            for (var i = 0; i < sheets.Count; i++)
                rels.Append($"<Relationship Id=\"rId{i + 1}\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet\" Target=\"worksheets/sheet{i + 1}.xml\"/>");
            rels.Append($"<Relationship Id=\"rId{sheets.Count + 1}\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/styles\" Target=\"styles.xml\"/>");
            rels.Append("</Relationships>");
            Add("xl/_rels/workbook.xml.rels", rels.ToString());

            // xl/styles.xml
            Add("xl/styles.xml",
                "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
                "<styleSheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\">" +
                "<numFmts count=\"1\"><numFmt numFmtId=\"164\" formatCode=\"dd\\.mm\\.yyyy\\ hh:mm\"/></numFmts>" +
                "<fonts count=\"2\">" +
                "<font><sz val=\"11\"/><name val=\"Calibri\"/></font>" +
                "<font><b/><sz val=\"11\"/><color rgb=\"FFFFFFFF\"/><name val=\"Calibri\"/></font>" +
                "</fonts>" +
                "<fills count=\"3\">" +
                "<fill><patternFill patternType=\"none\"/></fill>" +
                "<fill><patternFill patternType=\"gray125\"/></fill>" +
                "<fill><patternFill patternType=\"solid\"><fgColor rgb=\"FF2F5597\"/><bgColor indexed=\"64\"/></patternFill></fill>" +
                "</fills>" +
                "<borders count=\"1\"><border><left/><right/><top/><bottom/><diagonal/></border></borders>" +
                "<cellStyleXfs count=\"1\"><xf numFmtId=\"0\" fontId=\"0\" fillId=\"0\" borderId=\"0\"/></cellStyleXfs>" +
                "<cellXfs count=\"3\">" +
                "<xf numFmtId=\"0\" fontId=\"0\" fillId=\"0\" borderId=\"0\" xfId=\"0\"/>" +
                "<xf numFmtId=\"0\" fontId=\"1\" fillId=\"2\" borderId=\"0\" xfId=\"0\" applyFont=\"1\" applyFill=\"1\"/>" +
                "<xf numFmtId=\"164\" fontId=\"0\" fillId=\"0\" borderId=\"0\" xfId=\"0\" applyNumberFormat=\"1\"/>" +
                "</cellXfs>" +
                "<cellStyles count=\"1\"><cellStyle name=\"Normal\" xfId=\"0\" builtinId=\"0\"/></cellStyles>" +
                "</styleSheet>");

            // Worksheets
            for (var i = 0; i < sheets.Count; i++)
                Add($"xl/worksheets/sheet{i + 1}.xml", BuildSheetXml(sheets[i]));
        }

        private static string BuildSheetXml(Sheet sheet)
        {
            var colCount = sheet.Rows.Count > 0 ? sheet.Rows[0].Length : 1;
            var widths = new double[colCount];
            foreach (var row in sheet.Rows)
                for (var c = 0; c < row.Length; c++)
                {
                    var len = row[c] is DateTime ? 16 : (Convert.ToString(row[c], CultureInfo.InvariantCulture)?.Length ?? 0);
                    widths[c] = Math.Max(widths[c], len);
                }

            var sb = new StringBuilder();
            sb.Append("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>");
            sb.Append("<worksheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\">");
            sb.Append("<sheetViews><sheetView workbookViewId=\"0\">");
            sb.Append("<pane ySplit=\"1\" topLeftCell=\"A2\" activePane=\"bottomLeft\" state=\"frozen\"/>");
            sb.Append("</sheetView></sheetViews>");

            sb.Append("<cols>");
            for (var c = 0; c < colCount; c++)
            {
                var w = Math.Min(Math.Max(widths[c] + 2, 8), 60).ToString("0.##", CultureInfo.InvariantCulture);
                sb.Append($"<col min=\"{c + 1}\" max=\"{c + 1}\" width=\"{w}\" customWidth=\"1\"/>");
            }
            sb.Append("</cols>");

            sb.Append("<sheetData>");
            for (var r = 0; r < sheet.Rows.Count; r++)
            {
                var isHeader = r == 0;
                sb.Append($"<row r=\"{r + 1}\">");
                var row = sheet.Rows[r];
                for (var c = 0; c < row.Length; c++)
                {
                    var cellRef = ColName(c) + (r + 1);
                    var v = row[c];
                    switch (v)
                    {
                        case null:
                            break;
                        case DateTime dt:
                            sb.Append($"<c r=\"{cellRef}\" s=\"{StyleDate}\"><v>{dt.ToOADate().ToString("R", CultureInfo.InvariantCulture)}</v></c>");
                            break;
                        case int or long or short or byte or uint or ulong:
                            sb.Append($"<c r=\"{cellRef}\"><v>{Convert.ToString(v, CultureInfo.InvariantCulture)}</v></c>");
                            break;
                        case double d:
                            sb.Append($"<c r=\"{cellRef}\"><v>{d.ToString("R", CultureInfo.InvariantCulture)}</v></c>");
                            break;
                        default:
                            var style = isHeader ? StyleHeader : StyleDefault;
                            sb.Append($"<c r=\"{cellRef}\" s=\"{style}\" t=\"inlineStr\"><is><t xml:space=\"preserve\">{Esc(Convert.ToString(v, CultureInfo.InvariantCulture) ?? "")}</t></is></c>");
                            break;
                    }
                }
                sb.Append("</row>");
            }
            sb.Append("</sheetData>");

            if (sheet.AutoFilter && sheet.Rows.Count > 0)
                sb.Append($"<autoFilter ref=\"A1:{ColName(colCount - 1)}{sheet.Rows.Count}\"/>");

            sb.Append("</worksheet>");
            return sb.ToString();
        }

        private static string ColName(int index)
        {
            var name = "";
            index++;
            while (index > 0)
            {
                var m = (index - 1) % 26;
                name = (char)('A' + m) + name;
                index = (index - 1) / 26;
            }
            return name;
        }

        /// <summary>XML-escape and drop characters that are illegal in XML 1.0 (player names can contain anything).</summary>
        private static string Esc(string s)
        {
            var sb = new StringBuilder(s.Length);
            foreach (var ch in s)
            {
                if (ch < 0x20 && ch != '\t' && ch != '\n' && ch != '\r') continue;
                if (ch >= 0xD800 && ch <= 0xDFFF) { sb.Append(ch); continue; } // keep surrogate pairs
                switch (ch)
                {
                    case '&': sb.Append("&amp;"); break;
                    case '<': sb.Append("&lt;"); break;
                    case '>': sb.Append("&gt;"); break;
                    case '"': sb.Append("&quot;"); break;
                    case '\'': sb.Append("&apos;"); break;
                    default: sb.Append(ch); break;
                }
            }
            return sb.ToString();
        }
    }
}
