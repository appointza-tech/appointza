using appointza.Models;
using PdfSharpCore.Drawing;
using PdfSharpCore.Pdf;
using System.Globalization;
using System.Text;
using System.Xml.Linq;

namespace appointza.Services
{
    public class ReportExportService
    {
        private readonly ReportExecutionService _execution;
        private readonly ReportDefinitionService _definitions;

        public ReportExportService(ReportExecutionService execution, ReportDefinitionService definitions)
        {
            _execution = execution;
            _definitions = definitions;
        }

        public async Task<(byte[] bytes, string contentType, string fileName)> ExportForOrganisation(
            long reportId,
            ReportExportReq req)
        {
            var format = (req.format ?? "csv").Trim().ToLowerInvariant();
            var executed = await _execution.ExecuteForOrganisation(reportId, new ReportExecuteReq
            {
                parameters = req.parameters ?? new(),
            });

            var report = executed.report
                ?? await _definitions.GetById(reportId)
                ?? throw new Exception("Report not found.");

            // View already enforced during execute; re-check export permission.
            await _execution.EnsureOrgCanExport(report);

            if (format is "excel" or "xlsx" or "xls")
            {
                if (!report.export_excel) throw new Exception("Excel export is disabled for this report.");
            }
            else if (format == "pdf")
            {
                if (!report.export_pdf) throw new Exception("PDF export is disabled for this report.");
            }
            else if (!report.export_csv)
            {
                throw new Exception("CSV export is disabled for this report.");
            }

            var safeName = SanitizeFileName(string.IsNullOrWhiteSpace(report.name) ? "report" : report.name);

            return format switch
            {
                "excel" or "xlsx" or "xls" => (
                    BuildExcelXml(report, executed),
                    "application/vnd.ms-excel",
                    $"{safeName}.xls"),
                "pdf" => (
                    BuildPdf(report, executed),
                    "application/pdf",
                    $"{safeName}.pdf"),
                _ => (
                    Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(BuildCsv(report, executed))).ToArray(),
                    "text/csv; charset=utf-8",
                    $"{safeName}.csv"),
            };
        }

        public async Task<(byte[] bytes, string contentType, string fileName)> ExportPreview(
            ReportPreviewReq previewReq,
            string format)
        {
            var executed = await _execution.Preview(previewReq);
            var report = executed.report ?? new ReportDefinitionDto
            {
                name = "preview",
                columns = executed.columns.Select((c, i) => new ReportColumnDto
                {
                    column_key = c,
                    display_name = c,
                    is_visible = true,
                    sort_order = i,
                }).ToList(),
            };
            var safeName = SanitizeFileName(report.name);
            var f = (format ?? "csv").Trim().ToLowerInvariant();
            return f switch
            {
                "excel" or "xlsx" or "xls" => (BuildExcelXml(report, executed), "application/vnd.ms-excel", $"{safeName}.xls"),
                "pdf" => (BuildPdf(report, executed), "application/pdf", $"{safeName}.pdf"),
                _ => (
                    Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(BuildCsv(report, executed))).ToArray(),
                    "text/csv; charset=utf-8",
                    $"{safeName}.csv"),
            };
        }

        private static List<ReportColumnDto> VisibleColumns(ReportDefinitionDto report, ReportExecutionResult data)
        {
            if (report.columns != null && report.columns.Count > 0)
            {
                return report.columns
                    .Where(c => c.is_visible)
                    .OrderBy(c => c.sort_order)
                    .ThenBy(c => c.display_name)
                    .ToList();
            }
            return data.columns.Select((c, i) => new ReportColumnDto
            {
                column_key = c,
                display_name = c,
                is_visible = true,
                sort_order = i,
            }).ToList();
        }

        private static string Cell(Dictionary<string, object?> row, string key)
        {
            if (row.TryGetValue(key, out var v) && v != null) return Convert.ToString(v, CultureInfo.InvariantCulture) ?? "";
            var match = row.FirstOrDefault(kv => string.Equals(kv.Key, key, StringComparison.OrdinalIgnoreCase));
            return match.Key == null || match.Value == null
                ? ""
                : Convert.ToString(match.Value, CultureInfo.InvariantCulture) ?? "";
        }

        private static string BuildCsv(ReportDefinitionDto report, ReportExecutionResult data)
        {
            var cols = VisibleColumns(report, data);
            var sb = new StringBuilder();
            sb.AppendLine(string.Join(",", cols.Select(c => EscapeCsv(c.display_name.Length > 0 ? c.display_name : c.column_key))));
            foreach (var row in data.rows)
            {
                sb.AppendLine(string.Join(",", cols.Select(c => EscapeCsv(Cell(row, c.column_key)))));
            }
            return sb.ToString();
        }

        private static string EscapeCsv(string value)
        {
            if (value.Contains('"') || value.Contains(',') || value.Contains('\n') || value.Contains('\r'))
                return $"\"{value.Replace("\"", "\"\"")}\"";
            return value;
        }

        private static byte[] BuildExcelXml(ReportDefinitionDto report, ReportExecutionResult data)
        {
            var cols = VisibleColumns(report, data);
            XNamespace ss = "urn:schemas-microsoft-com:office:spreadsheet";
            var rows = new List<XElement>
            {
                new XElement(ss + "Row",
                    cols.Select(c => new XElement(ss + "Cell",
                        new XElement(ss + "Data",
                            new XAttribute(ss + "Type", "String"),
                            c.display_name.Length > 0 ? c.display_name : c.column_key))))
            };
            foreach (var row in data.rows)
            {
                rows.Add(new XElement(ss + "Row",
                    cols.Select(c => new XElement(ss + "Cell",
                        new XElement(ss + "Data",
                            new XAttribute(ss + "Type", "String"),
                            Cell(row, c.column_key))))));
            }

            var doc = new XDocument(
                new XDeclaration("1.0", "utf-8", "yes"),
                new XElement(ss + "Workbook",
                    new XAttribute(XNamespace.Xmlns + "ss", ss),
                    new XElement(ss + "Worksheet",
                        new XAttribute(ss + "Name", "Report"),
                        new XElement(ss + "Table", rows))));

            using var ms = new MemoryStream();
            using (var writer = new StreamWriter(ms, new UTF8Encoding(false), leaveOpen: true))
            {
                doc.Save(writer);
            }
            return ms.ToArray();
        }

        internal static byte[] BuildPdf(ReportDefinitionDto report, ReportExecutionResult data)
        {
            // Pure PDF 1.4 writer using built-in Type1 Helvetica / Helvetica-Bold fonts so Linux servers
            // without Arial/system TrueType fonts never fail PDF export.
            var cols = VisibleColumns(report, data);
            const double pageWidth = 842;  // A4 landscape
            const double pageHeight = 595;
            const double margin = 28;
            const double rowHeight = 15;
            double usableWidth = pageWidth - margin * 2;
            double colWidth = cols.Count == 0 ? usableWidth : usableWidth / cols.Count;

            static string PdfEscape(string? s)
            {
                if (string.IsNullOrEmpty(s)) return "";
                var sb = new StringBuilder(s.Length);
                foreach (var ch in s)
                {
                    if (ch == '\\' || ch == '(' || ch == ')') { sb.Append('\\').Append(ch); }
                    else if (ch >= 32 && ch <= 126) { sb.Append(ch); }
                    else if (ch == '₹') { sb.Append("Rs."); }
                    else if (ch == '·' || ch == '•') { sb.Append('-'); }
                    else if (ch == '…') { sb.Append("..."); }
                    else { sb.Append(' '); }
                }
                return sb.ToString();
            }

            var pageStreams = new List<string>();
            var current = new StringBuilder();
            double y = pageHeight - margin;

            void StartPage(bool firstPage)
            {
                current = new StringBuilder();
                y = pageHeight - margin;
                if (firstPage)
                {
                    current.AppendLine($"BT /F2 13 Tf {margin:0.##} {y - 12:0.##} Td ({PdfEscape(report.name)}) Tj ET");
                    y -= 22;
                    var subtitle = $"Rows: {data.row_count}  -  Generated: {DateTime.UtcNow:yyyy-MM-dd HH:mm} UTC";
                    current.AppendLine($"BT /F1 8 Tf {margin:0.##} {y - 8:0.##} Td ({PdfEscape(subtitle)}) Tj ET");
                    y -= 18;
                }
                // Table header
                current.AppendLine($"0.92 g {margin:0.##} {y - rowHeight:0.##} {usableWidth:0.##} {rowHeight:0.##} re f 0 g");
                double x = margin;
                foreach (var c in cols)
                {
                    var label = c.display_name.Length > 0 ? c.display_name : c.column_key;
                    current.AppendLine($"BT /F2 8 Tf {x + 2:0.##} {y - 11:0.##} Td ({PdfEscape(Truncate(label, 24))}) Tj ET");
                    x += colWidth;
                }
                y -= rowHeight;
            }

            StartPage(true);

            foreach (var row in data.rows)
            {
                if (y - rowHeight < margin)
                {
                    pageStreams.Add(current.ToString());
                    StartPage(false);
                }
                double x = margin;
                foreach (var c in cols)
                {
                    var text = Truncate(Cell(row, c.column_key), 30);
                    current.AppendLine($"BT /F1 7.5 Tf {x + 2:0.##} {y - 11:0.##} Td ({PdfEscape(text)}) Tj ET");
                    x += colWidth;
                }
                y -= rowHeight;
            }
            pageStreams.Add(current.ToString());

            // Assemble PDF 1.4 objects
            var objects = new List<string>();
            // 1: Catalog, 2: Pages, 3: Helvetica, 4: Helvetica-Bold
            objects.Add("<< /Type /Catalog /Pages 2 0 R >>");
            objects.Add(""); // placeholder for Pages
            objects.Add("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>");
            objects.Add("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica-Bold >>");

            var pageIds = new List<int>();
            foreach (var streamStr in pageStreams)
            {
                int contentId = objects.Count + 1;
                var streamBytes = Encoding.ASCII.GetByteCount(streamStr);
                objects.Add($"<< /Length {streamBytes} >>\nstream\n{streamStr}endstream");

                int pageId = objects.Count + 1;
                pageIds.Add(pageId);
                objects.Add($"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 {pageWidth:0.##} {pageHeight:0.##}] /Resources << /Font << /F1 3 0 R /F2 4 0 R >> >> /Contents {contentId} 0 R >>");
            }
            objects[1] = $"<< /Type /Pages /Kids [{string.Join(" ", pageIds.Select(id => $"{id} 0 R"))}] /Count {pageIds.Count} >>";

            using var ms = new MemoryStream();
            void WriteAscii(string s) { var b = Encoding.ASCII.GetBytes(s); ms.Write(b, 0, b.Length); }

            WriteAscii("%PDF-1.4\n");
            var offsets = new List<long> { 0 };
            for (int i = 0; i < objects.Count; i++)
            {
                offsets.Add(ms.Position);
                WriteAscii($"{i + 1} 0 obj\n{objects[i]}\nendobj\n");
            }
            long xrefPos = ms.Position;
            WriteAscii($"xref\n0 {objects.Count + 1}\n");
            WriteAscii("0000000000 65535 f \n");
            for (int i = 1; i < offsets.Count; i++)
            {
                WriteAscii($"{offsets[i]:0000000000} 00000 n \n");
            }
            WriteAscii($"trailer\n<< /Size {objects.Count + 1} /Root 1 0 R >>\nstartxref\n{xrefPos}\n%%EOF");
            return ms.ToArray();
        }

        private static string Truncate(string value, int max) =>
            string.IsNullOrEmpty(value) ? "" : value.Length <= max ? value : value[..(max - 1)] + "…";

        private static string SanitizeFileName(string name)
        {
            var invalid = Path.GetInvalidFileNameChars();
            var cleaned = new string(name.Select(ch => invalid.Contains(ch) ? '_' : ch).ToArray()).Trim();
            return string.IsNullOrWhiteSpace(cleaned) ? "report" : cleaned.Replace(' ', '_');
        }
    }
}
