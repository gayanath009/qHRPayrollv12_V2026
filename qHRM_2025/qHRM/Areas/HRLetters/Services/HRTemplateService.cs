using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Security;
using System.Text;
using Syncfusion.Drawing;
using Syncfusion.Pdf;
using Syncfusion.Pdf.Graphics;
using qHRM.Areas.HRLetters.Data;
using qHRM.Areas.HRLetters.ViewModels;
using qHRM.SharedSysFuncs;

namespace qHRM.Areas.HRLetters.Services
{
    public interface IHRTemplateService
    {
        string RenderLetterText(HRLetterRequest request, HRLetterTemplate template, EmployeeLetterProfileDto profile);
        byte[] GenerateDocx(HRLetterRequest request, HRLetterTemplate template, EmployeeLetterProfileDto profile);
        byte[] GeneratePdf(HRLetterRequest request, HRLetterTemplate template, EmployeeLetterProfileDto profile);
    }

    public class HRTemplateService : IHRTemplateService
    {
        public string RenderLetterText(HRLetterRequest request, HRLetterTemplate template, EmployeeLetterProfileDto profile)
        {
            if (template == null || string.IsNullOrWhiteSpace(template.BodyContent))
                return string.Empty;

            var tokens = BuildTokenMap(request, template, profile);
            var text = template.BodyContent;

            foreach (var kvp in tokens)
            {
                text = text.Replace("{{" + kvp.Key + "}}", kvp.Value ?? string.Empty);
            }

            // Normalize line endings, remove consecutive duplicate lines (e.g. duplicate "Embassy of United Kingdom"),
            // and drop empty "Embassy of" lines when VisaCountry is blank
            var rawLines = text.Replace("\r\n", "\n").Split('\n');
            var cleanedLines = new List<string>(rawLines.Length);
            string prevNonEmpty = null;
            foreach (var rawLine in rawLines)
            {
                var trimmed = rawLine.Trim();
                if (string.Equals(trimmed, "Embassy of", StringComparison.OrdinalIgnoreCase))
                    continue;

                if (!string.IsNullOrEmpty(trimmed))
                {
                    if (prevNonEmpty != null && string.Equals(trimmed, prevNonEmpty, StringComparison.OrdinalIgnoreCase))
                        continue;
                    prevNonEmpty = trimmed;
                }
                else
                {
                    prevNonEmpty = null;
                }
                cleanedLines.Add(rawLine);
            }
            text = string.Join("\n", cleanedLines);

            // Clean up double blank lines created by optional empty fields (e.g., BankAddress, SignatoryName)
            while (text.Contains("\n\n\n"))
                text = text.Replace("\n\n\n", "\n\n");

            return text.Trim();
        }

        public byte[] GenerateDocx(HRLetterRequest request, HRLetterTemplate template, EmployeeLetterProfileDto profile)
        {
            // If an explicit custom DOCX blob was uploaded for this template, replace placeholders in it
            if (template?.DocxBlob != null && template.DocxBlob.Length > 0)
            {
                var tokens = BuildTokenMap(request, template, profile);
                using var msCustom = new MemoryStream();
                msCustom.Write(template.DocxBlob, 0, template.DocxBlob.Length);
                msCustom.Position = 0;
                using (var archive = new ZipArchive(msCustom, ZipArchiveMode.Update, leaveOpen: true))
                {
                    var docEntry = archive.GetEntry("word/document.xml");
                    if (docEntry != null)
                    {
                        string xmlContent;
                        using (var reader = new StreamReader(docEntry.Open(), Encoding.UTF8))
                            xmlContent = reader.ReadToEnd();

                        foreach (var kvp in tokens)
                        {
                            var safeVal = SecurityElement.Escape(kvp.Value ?? string.Empty) ?? string.Empty;
                            xmlContent = xmlContent.Replace("{{" + kvp.Key + "}}", safeVal);
                        }

                        using var writer = new StreamWriter(docEntry.Open(), Encoding.UTF8);
                        writer.BaseStream.SetLength(0);
                        writer.Write(xmlContent);
                    }
                }
                return msCustom.ToArray();
            }

            // Otherwise build a clean, formatted WordprocessingML (.docx) document directly from the rendered template
            var renderedText = RenderLetterText(request, template, profile);
            return BuildOpenXmlDocx(renderedText, template?.SubjectLine ?? request.LetterCategory, request.RefNo);
        }

        public byte[] GeneratePdf(HRLetterRequest request, HRLetterTemplate template, EmployeeLetterProfileDto profile)
        {
            var renderedText = RenderLetterText(request, template, profile);
            return BuildLetterPdf(renderedText, template?.SubjectLine ?? request.LetterCategory, request.RefNo);
        }

        private static byte[] BuildLetterPdf(string renderedText, string subjectLine, string refNo)
        {
            using var document = new PdfDocument();
            document.PageSettings.Size = PdfPageSize.A4;
            document.PageSettings.Orientation = PdfPageOrientation.Portrait;
            document.PageSettings.Margins.Top = 78f;
            document.PageSettings.Margins.Bottom = 60f;
            document.PageSettings.Margins.Left = 58f;
            document.PageSettings.Margins.Right = 58f;

            document.DocumentInformation.Title = string.IsNullOrWhiteSpace(refNo)
                ? (subjectLine ?? "HR Letter")
                : $"{refNo} - {subjectLine}";
            document.DocumentInformation.Author = "Qatar Computer Services W.L.L.";

            var page = document.Pages.Add();
            float pageWidth = page.GetClientSize().Width;
            float pageHeight = page.GetClientSize().Height;

            var regularFont = new PdfStandardFont(PdfFontFamily.Helvetica, 11f, PdfFontStyle.Regular);
            var boldFont = new PdfStandardFont(PdfFontFamily.Helvetica, 11f, PdfFontStyle.Bold);
            var brush = PdfBrushes.Black;

            var layoutFormat = new PdfLayoutFormat
            {
                Layout = PdfLayoutType.Paginate,
                Break = PdfLayoutBreakType.FitPage
            };

            float y = 0f;
            var lines = (renderedText ?? string.Empty).Replace("\r\n", "\n").Split('\n');

            foreach (var rawLine in lines)
            {
                var line = SanitizePdfText(rawLine.TrimEnd());
                if (string.IsNullOrWhiteSpace(line))
                {
                    y += 12f;
                    if (y > pageHeight - 24f)
                    {
                        page = document.Pages.Add();
                        y = 0f;
                    }
                    continue;
                }

                bool isBoldHeading = line.StartsWith("TO WHOM IT MAY CONCERN", StringComparison.OrdinalIgnoreCase)
                                  || line.StartsWith("Subject:", StringComparison.OrdinalIgnoreCase)
                                  || line.StartsWith("Our Ref.:", StringComparison.OrdinalIgnoreCase)
                                  || line.StartsWith("Date:", StringComparison.OrdinalIgnoreCase);

                bool isJustified = line.Length > 75;
                var font = isBoldHeading ? boldFont : regularFont;

                var stringFormat = new PdfStringFormat
                {
                    Alignment = isJustified ? PdfTextAlignment.Justify : PdfTextAlignment.Left,
                    LineAlignment = PdfVerticalAlignment.Top,
                    WordWrap = PdfWordWrapType.Word,
                    LineSpacing = 4.5f
                };

                var textElement = new PdfTextElement(line, font, brush)
                {
                    StringFormat = stringFormat
                };

                var bounds = new RectangleF(0, y, pageWidth, pageHeight - y);
                var result = textElement.Draw(page, bounds, layoutFormat);
                page = result.Page;
                y = result.Bounds.Bottom + 7f;

                if (y > pageHeight - 24f)
                {
                    page = document.Pages.Add();
                    y = 0f;
                }
            }

            using var ms = new MemoryStream();
            document.Save(ms);
            return ms.ToArray();
        }

        private static string SanitizePdfText(string text)
        {
            if (string.IsNullOrEmpty(text)) return string.Empty;
            return text
                .Replace('\u2014', '-')   // em dash
                .Replace('\u2013', '-')   // en dash
                .Replace('\u2018', '\'')  // left single quote
                .Replace('\u2019', '\'')  // right single quote
                .Replace('\u201C', '"')   // left double quote
                .Replace('\u201D', '"')   // right double quote
                .Replace('\u00A0', ' ')   // non-breaking space
                .Replace('\u2022', '-')   // bullet
                .Replace("\u2026", "..."); // ellipsis
        }

        private Dictionary<string, string> BuildTokenMap(HRLetterRequest request, HRLetterTemplate template, EmployeeLetterProfileDto profile)
        {
            bool isFemale = string.Equals(profile?.Gender, "Female", StringComparison.OrdinalIgnoreCase)
                         || string.Equals(profile?.Gender, "F", StringComparison.OrdinalIgnoreCase)
                         || string.Equals(profile?.CourtesyTitle, "Ms.", StringComparison.OrdinalIgnoreCase)
                         || string.Equals(profile?.CourtesyTitle, "Mrs.", StringComparison.OrdinalIgnoreCase);

            string courtesy = !string.IsNullOrWhiteSpace(profile?.CourtesyTitle)
                ? profile.CourtesyTitle.Trim()
                : (isFemale ? "Ms." : "Mr.");
            if (!courtesy.EndsWith(".")) courtesy += ".";

            decimal salary = request.CurrentSalary ?? profile?.MonthlyGrossSalary ?? 0m;
            int wholeSalary = (int)Math.Floor(salary);
            string salaryInWords = wholeSalary > 0 ? SafeNumberToWords(wholeSalary) : "Zero";

            string facilityName = string.Equals(request.Purpose, "Other", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(request.PurposeOther)
                ? request.PurposeOther.Trim()
                : (request.Purpose ?? "Personal Loan");

            string purposeDetail = !string.IsNullOrWhiteSpace(request.PurposeOther)
                ? request.PurposeOther.Trim()
                : (request.Purpose ?? "General");

            bool isCeoSignatory = string.Equals(request.SignatureFlow, "AUTH_SIGNATORY", StringComparison.OrdinalIgnoreCase)
                               || string.Equals(request.WfCode, "HRL_VISA_AUTH", StringComparison.OrdinalIgnoreCase);

            string signatoryName = isCeoSignatory ? string.Empty : "Kaushalya Fonseka";
            string signatoryTitle = isCeoSignatory
                ? "Authorized Signatory"
                : (template?.SignatoryTitle ?? "Human Resource Manager");

            string visaCountry = (request.VisaCountry ?? string.Empty).Trim();
            if (visaCountry.StartsWith("Embassy of ", StringComparison.OrdinalIgnoreCase))
                visaCountry = visaCountry.Substring("Embassy of ".Length).Trim();

            var issueDate = request.CompletedDateTime ?? DateTime.Now;
            string dayOrdinal = GetDayWithOrdinal(issueDate.Day);

            string travelPeriod = string.Empty;
            if (request.TravelFromDate.HasValue && request.TravelToDate.HasValue)
            {
                travelPeriod = $"The employee is scheduled to travel from {request.TravelFromDate.Value:dd-MMM-yyyy} to {request.TravelToDate.Value:dd-MMM-yyyy} and will resume duties thereafter.";
            }

            string lastWorkingDay = request.LastWorkingDay.HasValue
                ? request.LastWorkingDay.Value.ToString("dd-MMM-yyyy")
                : DateTime.Today.ToString("dd-MMM-yyyy");

            return new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["ReferenceNumber"] = request.RefNo ?? string.Empty,
                ["Date"] = issueDate.ToString("dd MMMM yyyy", CultureInfo.InvariantCulture),
                ["Day"] = dayOrdinal,
                ["Month"] = issueDate.ToString("MMMM", CultureInfo.InvariantCulture),
                ["Year"] = issueDate.Year.ToString(),
                ["CompanyName"] = "Qatar Computer Services W.L.L.",
                ["CRNumber"] = "6816",
                ["CourtesyTitle"] = courtesy,
                ["FullName"] = profile?.FullName ?? string.Empty,
                ["EmployeeFullName"] = profile?.FullName ?? string.Empty,
                ["EmpId"] = profile?.EmpId ?? string.Empty,
                ["QIDNumber"] = profile?.QID ?? string.Empty,
                ["PassportNumber"] = profile?.PassportNumber ?? string.Empty,
                ["Nationality"] = profile?.Nationality ?? string.Empty,
                ["Department"] = profile?.Department ?? string.Empty,
                ["Designation"] = profile?.Designation ?? string.Empty,
                ["DateOfJoining"] = profile?.DateOfJoin.ToString("dd-MMM-yyyy") ?? string.Empty,
                ["WorkType"] = profile?.WorkType ?? string.Empty,
                ["SeatingLocation"] = profile?.SeatingLocation ?? string.Empty,
                ["BankName"] = !string.IsNullOrWhiteSpace(request.BankName) ? request.BankName : (profile?.BankName ?? string.Empty),
                ["BankAddress"] = request.BankAddress ?? string.Empty,
                ["BankAccountNumber"] = !string.IsNullOrWhiteSpace(request.AccountNumber) ? request.AccountNumber : (profile?.AccountNumber ?? string.Empty),
                ["SalaryAmount"] = salary.ToString("N2", CultureInfo.InvariantCulture),
                ["SalaryInWords"] = salaryInWords,
                ["FacilityName"] = facilityName,
                ["Addressee"] = !string.IsNullOrWhiteSpace(request.Addressee) ? request.Addressee : "TO WHOM IT MAY CONCERN",
                ["VisaCountry"] = visaCountry,
                ["VisaType"] = !string.IsNullOrWhiteSpace(request.VisaType) ? request.VisaType : "Visit Visa",
                ["PurposeDetail"] = purposeDetail,
                ["NocType"] = !string.IsNullOrWhiteSpace(request.NocType) ? request.NocType : purposeDetail,
                ["TravelPeriodText"] = travelPeriod,
                ["LastWorkingDay"] = lastWorkingDay,
                ["SignatoryName"] = signatoryName,
                ["SignatoryTitle"] = signatoryTitle,
                ["PronounSubject"] = isFemale ? "She" : "He",
                ["PronounSubjectLower"] = isFemale ? "she" : "he",
                ["PronounPossessive"] = isFemale ? "Her" : "His",
                ["PronounPossessiveLower"] = isFemale ? "her" : "his",
                ["PronounObject"] = isFemale ? "her" : "him"
            };
        }

        private static string SafeNumberToWords(int amount)
        {
            try
            {
                var words = NumberToWords.convert(amount);
                return string.IsNullOrWhiteSpace(words) ? amount.ToString("N0") : words.Trim();
            }
            catch
            {
                return amount.ToString("N0");
            }
        }

        private static string GetDayWithOrdinal(int day)
        {
            if (day >= 11 && day <= 13) return day + "th";
            return (day % 10) switch
            {
                1 => day + "st",
                2 => day + "nd",
                3 => day + "rd",
                _ => day + "th"
            };
        }

        private static byte[] BuildOpenXmlDocx(string renderedText, string subjectLine, string refNo)
        {
            var sbBody = new StringBuilder();

            var lines = (renderedText ?? string.Empty).Replace("\r\n", "\n").Split('\n');
            foreach (var rawLine in lines)
            {
                var line = rawLine.TrimEnd();
                if (string.IsNullOrWhiteSpace(line))
                {
                    sbBody.Append(@"<w:p><w:pPr><w:spacing w:after=""100""/></w:pPr></w:p>");
                    continue;
                }

                bool isBoldHeading = line.StartsWith("TO WHOM IT MAY CONCERN", StringComparison.OrdinalIgnoreCase)
                                  || line.StartsWith("Subject:", StringComparison.OrdinalIgnoreCase)
                                  || line.StartsWith("Our Ref.:", StringComparison.OrdinalIgnoreCase)
                                  || line.StartsWith("Date:", StringComparison.OrdinalIgnoreCase);

                bool isJustified = line.Length > 75;
                string alignXml = isJustified ? @"<w:jc w:val=""both""/>" : string.Empty;
                string boldXml = isBoldHeading ? "<w:b/>" : string.Empty;
                string escaped = SecurityElement.Escape(line) ?? string.Empty;

                sbBody.Append($@"
                <w:p>
                    <w:pPr>{alignXml}<w:spacing w:after=""120"" w:line=""276"" w:lineRule=""auto""/></w:pPr>
                    <w:r>
                        <w:rPr>{boldXml}<w:sz w:val=""22""/><w:rFonts w:ascii=""Calibri"" w:hAnsi=""Calibri""/></w:rPr>
                        <w:t xml:space=""preserve"">{escaped}</w:t>
                    </w:r>
                </w:p>");
            }

            string documentXml = $@"<?xml version=""1.0"" encoding=""UTF-8"" standalone=""yes""?>
<w:document xmlns:w=""http://schemas.openxmlformats.org/wordprocessingml/2006/main"">
  <w:body>
    {sbBody}
    <w:sectPr>
      <w:pgSz w:w=""11906"" w:h=""16838""/>
      <w:pgMar w:top=""1440"" w:right=""1440"" w:bottom=""1440"" w:left=""1440"" w:header=""720"" w:footer=""720"" w:gutter=""0""/>
    </w:sectPr>
  </w:body>
</w:document>";

            const string contentTypesXml = @"<?xml version=""1.0"" encoding=""UTF-8"" standalone=""yes""?>
<Types xmlns=""http://schemas.openxmlformats.org/package/2006/content-types"">
  <Default Extension=""rels"" ContentType=""application/vnd.openxmlformats-package.relationships+xml""/>
  <Default Extension=""xml"" ContentType=""application/xml""/>
  <Override PartName=""/word/document.xml"" ContentType=""application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml""/>
</Types>";

            const string relsXml = @"<?xml version=""1.0"" encoding=""UTF-8"" standalone=""yes""?>
<Relationships xmlns=""http://schemas.openxmlformats.org/package/2006/relationships"">
  <Relationship Id=""rId1"" Type=""http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument"" Target=""word/document.xml""/>
</Relationships>";

            using var ms = new MemoryStream();
            using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
            {
                AddZipEntry(zip, "[Content_Types].xml", contentTypesXml);
                AddZipEntry(zip, "_rels/.rels", relsXml);
                AddZipEntry(zip, "word/document.xml", documentXml);
            }
            return ms.ToArray();
        }

        private static void AddZipEntry(ZipArchive zip, string path, string content)
        {
            var entry = zip.CreateEntry(path, CompressionLevel.Optimal);
            using var writer = new StreamWriter(entry.Open(), new UTF8Encoding(false));
            writer.Write(content);
        }
    }
}
