using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using qHRM.Areas.Payroll.Models;
using qHRM.SharedSysFuncs;
using Syncfusion.Drawing;
using Syncfusion.Pdf;
using Syncfusion.Pdf.Graphics;
using Syncfusion.Pdf.Security;

namespace qHRM.Areas.Payroll.Reports
{
    public class PaySlipEmployeeMeta
    {
        public string QatarId { get; set; }
        public DateTime? JoinedDate { get; set; }
        public string IbanNo { get; set; }
        public DateTime? PayDate { get; set; }
        public decimal? PaidDays { get; set; }
        public decimal? LopDays { get; set; }
    }

    public static class PaySlipPdfReport
    {
        public static byte[] GeneratePaySlipPdf(
            IEnumerable<PrSalarySheetView> slips,
            string webRootPath,
            string customPeriod = null,
            string password = null,
            IDictionary<int, PaySlipEmployeeMeta> empMetaMap = null)
        {
            using (PdfDocument document = new PdfDocument())
            {
                document.PageSettings.Size = PdfPageSize.A4;
                document.PageSettings.Orientation = PdfPageOrientation.Portrait;
                document.PageSettings.Margins.All = 0;

                if (!string.IsNullOrWhiteSpace(password))
                {
                    document.Security.KeySize = PdfEncryptionKeySize.Key256BitRevision6;
                    document.Security.Algorithm = PdfEncryptionAlgorithm.AES;
                    document.Security.Permissions = PdfPermissionsFlags.Print | PdfPermissionsFlags.FullQualityPrint;
                    document.Security.UserPassword = password.Trim();
                    document.Security.OwnerPassword = password.Trim();
                }

                string logoPath = Path.Combine(webRootPath, "images", "qcs.png");
                string stampPath = Path.Combine(webRootPath, "images", "rubbrStmp.png");

                FileStream logoStream = null;
                PdfBitmap logoBitmap = null;
                if (File.Exists(logoPath))
                {
                    try
                    {
                        logoStream = new FileStream(logoPath, FileMode.Open, FileAccess.Read, FileShare.Read);
                        logoBitmap = new PdfBitmap(logoStream);
                    }
                    catch { }
                }

                FileStream stampStream = null;
                PdfBitmap stampBitmap = null;
                if (File.Exists(stampPath))
                {
                    try
                    {
                        stampStream = new FileStream(stampPath, FileMode.Open, FileAccess.Read, FileShare.Read);
                        stampBitmap = new PdfBitmap(stampStream);
                    }
                    catch { }
                }

                // Typography
                PdfFont fontCompany = new PdfStandardFont(PdfFontFamily.Helvetica, 13.5f, PdfFontStyle.Bold);
                PdfFont fontAddress = new PdfStandardFont(PdfFontFamily.Helvetica, 8.2f, PdfFontStyle.Regular);
                PdfFont fontPeriodLbl = new PdfStandardFont(PdfFontFamily.Helvetica, 8.5f, PdfFontStyle.Regular);
                PdfFont fontPeriodVal = new PdfStandardFont(PdfFontFamily.Helvetica, 11.5f, PdfFontStyle.Bold);

                PdfFont fontSectionHdr = new PdfStandardFont(PdfFontFamily.Helvetica, 8.2f, PdfFontStyle.Bold);
                PdfFont fontLabel = new PdfStandardFont(PdfFontFamily.Helvetica, 9f, PdfFontStyle.Regular);
                PdfFont fontValue = new PdfStandardFont(PdfFontFamily.Helvetica, 9f, PdfFontStyle.Regular);
                PdfFont fontValueBold = new PdfStandardFont(PdfFontFamily.Helvetica, 9f, PdfFontStyle.Bold);

                PdfFont fontNetHero = new PdfStandardFont(PdfFontFamily.Helvetica, 16.5f, PdfFontStyle.Bold);
                PdfFont fontNetSub = new PdfStandardFont(PdfFontFamily.Helvetica, 8.5f, PdfFontStyle.Regular);

                PdfFont fontTblHdr = new PdfStandardFont(PdfFontFamily.Helvetica, 8.5f, PdfFontStyle.Bold);
                PdfFont fontTblRow = new PdfStandardFont(PdfFontFamily.Helvetica, 9f, PdfFontStyle.Regular);
                PdfFont fontTblAmt = new PdfStandardFont(PdfFontFamily.Helvetica, 9f, PdfFontStyle.Bold);
                PdfFont fontTblTotal = new PdfStandardFont(PdfFontFamily.Helvetica, 9.2f, PdfFontStyle.Bold);

                PdfFont fontNetBoxTitle = new PdfStandardFont(PdfFontFamily.Helvetica, 9.2f, PdfFontStyle.Bold);
                PdfFont fontNetBoxSub = new PdfStandardFont(PdfFontFamily.Helvetica, 8.2f, PdfFontStyle.Regular);
                PdfFont fontNetBoxAmt = new PdfStandardFont(PdfFontFamily.Helvetica, 11f, PdfFontStyle.Bold);

                PdfFont fontWordsLbl = new PdfStandardFont(PdfFontFamily.Helvetica, 8.5f, PdfFontStyle.Regular);
                PdfFont fontWordsVal = new PdfStandardFont(PdfFontFamily.Helvetica, 8.5f, PdfFontStyle.Bold);

                PdfFont fontFootBold = new PdfStandardFont(PdfFontFamily.Helvetica, 9f, PdfFontStyle.Bold);
                PdfFont fontFootItalic = new PdfStandardFont(PdfFontFamily.Helvetica, 8.5f, PdfFontStyle.Italic);

                // Colors & Brushes
                PdfBrush brushDark = new PdfSolidBrush(new PdfColor(24, 28, 36));
                PdfBrush brushBlack = PdfBrushes.Black;
                PdfBrush brushMuted = new PdfSolidBrush(new PdfColor(100, 110, 122));
                PdfBrush brushGreenText = new PdfSolidBrush(new PdfColor(56, 122, 82));
                PdfBrush brushMintBg = new PdfSolidBrush(new PdfColor(236, 250, 241));
                PdfBrush brushGreenAccent = new PdfSolidBrush(new PdfColor(34, 197, 94));
                PdfBrush brushTotalBg = new PdfSolidBrush(new PdfColor(246, 248, 250));
                PdfBrush brushWhite = PdfBrushes.White;

                PdfPen penDivider = new PdfPen(new PdfColor(220, 226, 232), 0.75f);
                PdfPen penCardBorder = new PdfPen(new PdfColor(210, 218, 226), 0.8f);
                PdfPen penDashed = new PdfPen(new PdfColor(200, 208, 218), 0.75f)
                {
                    DashStyle = PdfDashStyle.Dash
                };

                // Alignments
                PdfStringFormat fmtLeft = new PdfStringFormat { Alignment = PdfTextAlignment.Left, LineAlignment = PdfVerticalAlignment.Middle };
                PdfStringFormat fmtRight = new PdfStringFormat { Alignment = PdfTextAlignment.Right, LineAlignment = PdfVerticalAlignment.Middle };
                PdfStringFormat fmtLeftTop = new PdfStringFormat { Alignment = PdfTextAlignment.Left, LineAlignment = PdfVerticalAlignment.Top };
                PdfStringFormat fmtRightTop = new PdfStringFormat { Alignment = PdfTextAlignment.Right, LineAlignment = PdfVerticalAlignment.Top };

                float marginX = 36f;
                float contentW = 523f; // 595 - 72

                foreach (var slip in slips)
                {
                    PdfPage page = document.Pages.Add();
                    PdfGraphics g = page.Graphics;

                    PaySlipEmployeeMeta meta = null;
                    if (empMetaMap != null && empMetaMap.TryGetValue(slip.Emp_Sys_Id, out var m))
                    {
                        meta = m;
                    }

                    // Resolve Period & Pay Date
                    string periodTxt = !string.IsNullOrWhiteSpace(customPeriod)
                        ? customPeriod
                        : (!string.IsNullOrWhiteSpace(slip.YrMntTxt)
                            ? slip.YrMntTxt
                            : (slip.EftYr > 0 && slip.EftMnt > 0
                                ? new DateTime(slip.EftYr, slip.EftMnt, 1).ToString("MMMM yyyy", CultureInfo.InvariantCulture)
                                : DateTime.Today.ToString("MMMM yyyy", CultureInfo.InvariantCulture)));

                    DateTime payDate = meta?.PayDate
                        ?? (slip.EftYr > 0 && slip.EftMnt > 0
                            ? new DateTime(slip.EftYr, slip.EftMnt, 1).AddMonths(1)
                            : new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1).AddMonths(1));

                    string qatarId = !string.IsNullOrWhiteSpace(meta?.QatarId) ? meta.QatarId.Trim() : "—";
                    string joinedDateStr = meta?.JoinedDate.HasValue == true && meta.JoinedDate.Value.Year > 1900
                        ? meta.JoinedDate.Value.ToString("dd MMM yyyy", CultureInfo.InvariantCulture)
                        : "—";
                    string ibanNo = !string.IsNullOrWhiteSpace(meta?.IbanNo)
                        ? meta.IbanNo.Trim()
                        : (!string.IsNullOrWhiteSpace(slip.BnkAcct) ? slip.BnkAcct.Trim() : "—");

                    decimal lopDays = meta?.LopDays ?? 0m;
                    if (lopDays == 0m && slip.NoPay > 0m && slip.GrossSalary > 0m)
                    {
                        decimal dailyRate = slip.GrossSalary / 30m;
                        if (dailyRate > 0m)
                        {
                            lopDays = Math.Round(slip.NoPay / dailyRate, 1, MidpointRounding.AwayFromZero);
                        }
                    }
                    decimal paidDays = meta?.PaidDays ?? Math.Max(0m, 30m - lopDays);

                    float y = 34f;

                    // =========================================================================
                    // 1. TOP HEADER (Logo + Company Info on Left, Payslip Period on Right)
                    // =========================================================================
                    float logoAreaW = 0f;
                    if (logoBitmap != null)
                    {
                        float lH = 22f;
                        float lW = lH * (203f / 59f);
                        g.DrawImage(logoBitmap, marginX, y + 6f, lW, lH);
                        logoAreaW = lW + 12f;
                    }

                    float compX = marginX + logoAreaW;
                    float compW = contentW - logoAreaW - 140f;
                    g.DrawString("Qatar Computer Services WLL", fontCompany, brushDark, new RectangleF(compX, y, compW, 18f), fmtLeftTop);
                    g.DrawString("No. 352, GRIDCO III Building - P Floor, Rawdat Al Khail Street No. 230,", fontAddress, brushMuted, new RectangleF(compX, y + 18f, compW, 12f), fmtLeftTop);
                    g.DrawString("Zone No. 24, Doha, Qatar", fontAddress, brushMuted, new RectangleF(compX, y + 30f, compW, 12f), fmtLeftTop);

                    // Right side: Payslip For the Month + Period
                    float periodBoxW = 140f;
                    float periodBoxX = marginX + contentW - periodBoxW;
                    g.DrawString("Payslip For the Month", fontPeriodLbl, brushMuted, new RectangleF(periodBoxX, y + 4f, periodBoxW, 13f), fmtRightTop);
                    g.DrawString(periodTxt, fontPeriodVal, brushBlack, new RectangleF(periodBoxX, y + 18f, periodBoxW, 18f), fmtRightTop);

                    y += 52f;
                    g.DrawLine(penDivider, marginX, y, marginX + contentW, y);
                    y += 18f;

                    // =========================================================================
                    // 2. EMPLOYEE SUMMARY (Left) + NET PAY CARD (Right)
                    // =========================================================================
                    float leftW = 305f;
                    float rightW = 198f;
                    float rightX = marginX + contentW - rightW;

                    // Left: EMPLOYEE SUMMARY
                    g.DrawString("EMPLOYEE SUMMARY", fontSectionHdr, brushMuted, new RectangleF(marginX, y, leftW, 14f), fmtLeft);
                    float infoY = y + 18f;
                    float lblW = 92f;
                    float colW = 12f;
                    float valW = leftW - lblW - colW;
                    float infoRowH = 17.5f;

                    DrawSummaryLine(g, "Employee Name", slip.Full_Name ?? "", marginX, infoY, lblW, colW, valW, infoRowH, fontLabel, fontValue, brushMuted, brushBlack, fmtLeft);
                    infoY += infoRowH;
                    DrawSummaryLine(g, "Designation", slip.Designation ?? "", marginX, infoY, lblW, colW, valW, infoRowH, fontLabel, fontValue, brushMuted, brushBlack, fmtLeft);
                    infoY += infoRowH;
                    DrawSummaryLine(g, "Employee ID", slip.Emp_Id ?? "", marginX, infoY, lblW, colW, valW, infoRowH, fontLabel, fontValue, brushMuted, brushBlack, fmtLeft);
                    infoY += infoRowH;
                    DrawSummaryLine(g, "Qatar ID", qatarId, marginX, infoY, lblW, colW, valW, infoRowH, fontLabel, fontValue, brushMuted, brushBlack, fmtLeft);
                    infoY += infoRowH;
                    DrawSummaryLine(g, "Date of Joining", joinedDateStr, marginX, infoY, lblW, colW, valW, infoRowH, fontLabel, fontValue, brushMuted, brushBlack, fmtLeft);
                    infoY += infoRowH;
                    DrawSummaryLine(g, "Pay Period", periodTxt, marginX, infoY, lblW, colW, valW, infoRowH, fontLabel, fontValue, brushMuted, brushBlack, fmtLeft);
                    infoY += infoRowH;
                    DrawSummaryLine(g, "Pay Date", payDate.ToString("dd MMM yyyy", CultureInfo.InvariantCulture), marginX, infoY, lblW, colW, valW, infoRowH, fontLabel, fontValue, brushMuted, brushBlack, fmtLeft);
                    infoY += infoRowH;
                    DrawSummaryLine(g, "IBAN No", ibanNo, marginX, infoY, lblW, colW, valW, infoRowH, fontLabel, fontValue, brushMuted, brushBlack, fmtLeft);
                    infoY += infoRowH;

                    // Right: Total Net Pay Card
                    float cardY = y + 16f;
                    float cardTopH = 66f;
                    float cardBotH = 54f;
                    float cardH = cardTopH + cardBotH;
                    float cardRadius = 8f;

                    // Fill top mint section (clipped to rounded top corners via rounded rect + bottom white rect)
                    DrawRoundedRect(g, brushMintBg, null, rightX, cardY, rightW, cardH, cardRadius);
                    g.DrawRectangle(brushWhite, rightX + 1f, cardY + cardTopH, rightW - 2f, cardBotH - cardRadius);
                    DrawRoundedRect(g, brushWhite, null, rightX + 1f, cardY + cardTopH, rightW - 2f, cardBotH - 1f, cardRadius);
                    // Cover top rounded corners of bottom white section so seam is flat
                    g.DrawRectangle(brushWhite, rightX + 1f, cardY + cardTopH, rightW - 2f, cardRadius);

                    // Outer border of Net Pay card
                    DrawRoundedRect(g, null, penCardBorder, rightX, cardY, rightW, cardH, cardRadius);

                    // Green vertical accent bar inside top section
                    g.DrawRectangle(brushGreenAccent, rightX + 14f, cardY + 14f, 3f, 36f);

                    // Net Pay Amount & Subtitle
                    g.DrawString($"QAR {FormatMoney(slip.NtSlry)}", fontNetHero, brushBlack, new RectangleF(rightX + 24f, cardY + 13f, rightW - 32f, 22f), fmtLeft);
                    g.DrawString("Total Net Pay", fontNetSub, brushGreenText, new RectangleF(rightX + 24f, cardY + 36f, rightW - 32f, 15f), fmtLeft);

                    // Dashed divider inside card
                    g.DrawLine(penDashed, rightX + 14f, cardY + cardTopH, rightX + rightW - 14f, cardY + cardTopH);

                    // Paid Days & LOP Days
                    float daysY = cardY + cardTopH + 10f;
                    DrawSummaryLine(g, "Paid Days", FormatDays(paidDays), rightX + 16f, daysY, 84f, 10f, rightW - 122f, 17f, fontLabel, fontValueBold, brushMuted, brushBlack, fmtLeft);
                    DrawSummaryLine(g, "LOP Days", FormatDays(lopDays), rightX + 16f, daysY + 18f, 84f, 10f, rightW - 122f, 17f, fontLabel, fontValueBold, brushMuted, brushBlack, fmtLeft);

                    // Move Y past Employee Summary section + dashed full-width divider
                    y = Math.Max(infoY, cardY + cardH) + 14f;
                    g.DrawLine(penDashed, marginX, y, marginX + contentW, y);
                    y += 18f;

                    // =========================================================================
                    // 3. EARNINGS & DEDUCTIONS SIDE-BY-SIDE ROUNDED TABLE
                    // =========================================================================
                    var earnings = new List<(string Label, decimal Amount)>
                    {
                        ("Basic", slip.BasicSalary)
                    };
                    if (slip.HouseRent > 0) earnings.Add(("Housing Allowance", slip.HouseRent));
                    if (slip.Transport > 0) earnings.Add(("Transport Allowance", slip.Transport));
                    if (slip.Position > 0) earnings.Add(("Position Allowance", slip.Position));
                    if (slip.Mobile > 0) earnings.Add(("Mobile Allowance", slip.Mobile));
                    if (slip.MedicalAllowance > 0) earnings.Add(("Medical Allowance", slip.MedicalAllowance));
                    if (slip.ProjectAllowance > 0) earnings.Add(("Project Allowance", slip.ProjectAllowance));
                    if (slip.SpcAllowance > 0) earnings.Add(("Special Allowance", slip.SpcAllowance));
                    if (slip.OthrAlwnc > 0) earnings.Add(("Other Allowance", slip.OthrAlwnc));
                    if (slip.Incentives > 0) earnings.Add(("Incentives", slip.Incentives));
                    if (slip.Overtime > 0) earnings.Add(("Overtime", slip.Overtime));
                    if (slip.BonusAmt > 0) earnings.Add(("Bonus", slip.BonusAmt));
                    if (slip.AirTcktFee > 0) earnings.Add(("Air Ticket Allowance", slip.AirTcktFee));
                    if (slip.AnlLvEnchmnt > 0) earnings.Add(("Leave Encashment", slip.AnlLvEnchmnt));
                    if (slip.OthrPmt > 0) earnings.Add(("Other Adjustments", slip.OthrPmt));

                    var deductions = new List<(string Label, decimal Amount)>();
                    if (slip.SalaryAdvance > 0) deductions.Add(("Salary Advance", slip.SalaryAdvance));
                    if (slip.StaffLoans > 0) deductions.Add(("Staff Loan", slip.StaffLoans));
                    if (slip.NoPay > 0) deductions.Add(("Loss of Pay (LOP)", slip.NoPay));
                    if (slip.OthrRcvryAmt > 0) deductions.Add(("Other Deductions", slip.OthrRcvryAmt));

                    int maxItemRows = Math.Max(4, Math.Max(earnings.Count, deductions.Count));
                    float tblHdrH = 26f;
                    float tblRowH = 22f;
                    float tblFootH = 28f;
                    float tblPadTop = 6f;
                    float tblBodyH = maxItemRows * tblRowH + 8f;
                    float tblTotalH = tblPadTop + tblHdrH + tblBodyH + tblFootH;
                    float tblRadius = 8f;

                    float halfW = contentW / 2f;
                    float padX = 14f;
                    float colGap = 14f;

                    float eLabelX = marginX + padX;
                    float eRightEdge = marginX + halfW - colGap / 2f;
                    float eColW = eRightEdge - eLabelX;

                    float dLabelX = marginX + halfW + colGap / 2f;
                    float dRightEdge = marginX + contentW - padX;
                    float dColW = dRightEdge - dLabelX;

                    // Outer rounded box background (white)
                    DrawRoundedRect(g, brushWhite, null, marginX, y, contentW, tblTotalH, tblRadius);

                    // Footer gray strip inside bottom of table
                    float footY = y + tblTotalH - tblFootH;
                    DrawRoundedRect(g, brushTotalBg, null, marginX + 0.5f, footY, contentW - 1f, tblFootH - 0.5f, tblRadius);
                    g.DrawRectangle(brushTotalBg, marginX + 0.5f, footY, contentW - 1f, tblRadius);

                    // Outer border of Earnings/Deductions card
                    DrawRoundedRect(g, null, penCardBorder, marginX, y, contentW, tblTotalH, tblRadius);

                    // Table Headers
                    float hdrY = y + tblPadTop;
                    g.DrawString("EARNINGS", fontTblHdr, brushDark, new RectangleF(eLabelX, hdrY, eColW - 80f, tblHdrH), fmtLeft);
                    g.DrawString("AMOUNT", fontTblHdr, brushDark, new RectangleF(eRightEdge - 80f, hdrY, 80f, tblHdrH), fmtRight);

                    g.DrawString("DEDUCTIONS", fontTblHdr, brushDark, new RectangleF(dLabelX, hdrY, dColW - 80f, tblHdrH), fmtLeft);
                    g.DrawString("AMOUNT", fontTblHdr, brushDark, new RectangleF(dRightEdge - 80f, hdrY, 80f, tblHdrH), fmtRight);

                    // Dashed underlines under EARNINGS and DEDUCTIONS headers
                    float hdrLineY = hdrY + tblHdrH;
                    g.DrawLine(penDashed, eLabelX, hdrLineY, eRightEdge, hdrLineY);
                    g.DrawLine(penDashed, dLabelX, hdrLineY, dRightEdge, hdrLineY);

                    // Data rows
                    float rowY = hdrLineY + 6f;
                    for (int i = 0; i < maxItemRows; i++)
                    {
                        if (i < earnings.Count)
                        {
                            var item = earnings[i];
                            g.DrawString(item.Label, fontTblRow, brushDark, new RectangleF(eLabelX, rowY, eColW - 85f, tblRowH), fmtLeft);
                            g.DrawString(FormatMoney(item.Amount), fontTblAmt, brushBlack, new RectangleF(eRightEdge - 85f, rowY, 85f, tblRowH), fmtRight);
                        }
                        if (i < deductions.Count)
                        {
                            var item = deductions[i];
                            g.DrawString(item.Label, fontTblRow, brushDark, new RectangleF(dLabelX, rowY, dColW - 85f, tblRowH), fmtLeft);
                            g.DrawString(FormatMoney(item.Amount), fontTblAmt, brushBlack, new RectangleF(dRightEdge - 85f, rowY, 85f, tblRowH), fmtRight);
                        }
                        rowY += tblRowH;
                    }

                    // Bottom Totals inside the box
                    g.DrawString("Gross Earnings", fontTblTotal, brushBlack, new RectangleF(eLabelX, footY, eColW - 105f, tblFootH), fmtLeft);
                    g.DrawString($"QAR {FormatMoney(slip.GrossSalary)}", fontTblTotal, brushBlack, new RectangleF(eRightEdge - 105f, footY, 105f, tblFootH), fmtRight);

                    g.DrawString("Total Deductions", fontTblTotal, brushBlack, new RectangleF(dLabelX, footY, dColW - 105f, tblFootH), fmtLeft);
                    g.DrawString($"QAR {FormatMoney(slip.TotalDeductions)}", fontTblTotal, brushBlack, new RectangleF(dRightEdge - 105f, footY, 105f, tblFootH), fmtRight);

                    y += tblTotalH + 18f;

                    // =========================================================================
                    // 4. TOTAL NET PAYABLE BOX
                    // =========================================================================
                    float netBoxH = 44f;
                    float netRightW = 132f;
                    float netRightX = marginX + contentW - netRightW;
                    float netRadius = 7f;

                    DrawRoundedRect(g, brushWhite, null, marginX, y, contentW, netBoxH, netRadius);
                    // Mint green right highlight panel
                    DrawRoundedRect(g, brushMintBg, null, netRightX, y + 0.5f, netRightW - 0.5f, netBoxH - 1f, netRadius);
                    g.DrawRectangle(brushMintBg, netRightX, y + 0.5f, netRadius, netBoxH - 1f);
                    // Outer border
                    DrawRoundedRect(g, null, penCardBorder, marginX, y, contentW, netBoxH, netRadius);

                    g.DrawString("TOTAL NET PAYABLE", fontNetBoxTitle, brushBlack, new RectangleF(marginX + 14f, y + 8f, contentW - netRightW - 24f, 14f), fmtLeft);
                    g.DrawString("Gross Earnings - Total Deductions", fontNetBoxSub, brushMuted, new RectangleF(marginX + 14f, y + 22f, contentW - netRightW - 24f, 14f), fmtLeft);
                    g.DrawString($"QAR {FormatMoney(slip.NtSlry)}", fontNetBoxAmt, brushBlack, new RectangleF(netRightX + 6f, y, netRightW - 18f, netBoxH), fmtRight);

                    y += netBoxH + 14f;

                    // =========================================================================
                    // 5. AMOUNT IN WORDS
                    // =========================================================================
                    string wordsText = ConvertAmountToQarWords(slip.NtSlry);
                    string prefixLbl = "Amount In Words : ";
                    SizeF valSize = fontWordsVal.MeasureString(wordsText);
                    SizeF lblSize = fontWordsLbl.MeasureString(prefixLbl);
                    float totalWordsW = lblSize.Width + valSize.Width;
                    float wordsStartX = Math.Max(marginX, marginX + contentW - totalWordsW);

                    g.DrawString(prefixLbl, fontWordsLbl, brushMuted, new RectangleF(wordsStartX, y, lblSize.Width + 2f, 15f), fmtLeft);
                    g.DrawString(wordsText, fontWordsVal, brushDark, new RectangleF(wordsStartX + lblSize.Width, y, contentW - (wordsStartX - marginX) - lblSize.Width + 4f, 15f), fmtLeft);

                    y += 22f;
                    g.DrawLine(penDivider, marginX, y, marginX + contentW, y);
                    y += 22f;

                    // =========================================================================
                    // 6. FOOTER: SYSTEM GENERATED NOTICE, SYSTEM DATE & RUBBER STAMP
                    // =========================================================================
                    float footLeftW = contentW - 110f;
                    g.DrawString("This is a system generated document. No signature required.", fontFootBold, brushDark, new RectangleF(marginX, y, footLeftW, 15f), fmtLeft);

                    string printTime = !string.IsNullOrWhiteSpace(slip.PrntTime)
                        ? slip.PrntTime
                        : DateTime.Now.ToString("dd MMM yyyy hh:mm:ss tt", CultureInfo.InvariantCulture);
                    g.DrawString(printTime, fontFootItalic, brushMuted, new RectangleF(marginX, y + 17f, footLeftW, 14f), fmtLeft);

                    // Rubber stamp on right (preserved as-is)
                    if (stampBitmap != null)
                    {
                        float sSize = 88f;
                        float sX = marginX + contentW - sSize - 4f;
                        float sY = y - 10f;
                        g.DrawImage(stampBitmap, sX, sY, sSize, sSize);
                    }
                }

                if (document.Pages.Count == 0)
                {
                    document.Pages.Add();
                }

                byte[] bytes;
                using (MemoryStream ms = new MemoryStream())
                {
                    document.Save(ms);
                    bytes = ms.ToArray();
                }

                logoStream?.Dispose();
                stampStream?.Dispose();
                return bytes;
            }
        }

        private static string FormatMoney(decimal amt)
        {
            return amt.ToString("#,##0.00", CultureInfo.InvariantCulture);
        }

        private static string FormatDays(decimal days)
        {
            return days % 1m == 0m
                ? ((int)days).ToString(CultureInfo.InvariantCulture)
                : days.ToString("0.##", CultureInfo.InvariantCulture);
        }

        private static string ConvertAmountToQarWords(decimal amount)
        {
            try
            {
                decimal absAmt = Math.Abs(amount);
                int whole = (int)Math.Floor(absAmt);
                int dirhams = (int)Math.Round((absAmt - whole) * 100m, 0, MidpointRounding.AwayFromZero);
                if (dirhams >= 100)
                {
                    whole += 1;
                    dirhams -= 100;
                }

                string wholeWords = whole == 0 ? "Zero" : NumberToWords.convert(whole);
                // Clean extra double spaces from NumberToWords
                while (wholeWords.Contains("  ")) wholeWords = wholeWords.Replace("  ", " ");
                wholeWords = wholeWords.Trim();

                if (dirhams > 0)
                {
                    string dirhamWords = NumberToWords.convert(dirhams);
                    while (dirhamWords.Contains("  ")) dirhamWords = dirhamWords.Replace("  ", " ");
                    return $"Qatari Riyal {wholeWords} and {dirhamWords.Trim()} Dirhams";
                }

                return $"Qatari Riyal {wholeWords}";
            }
            catch
            {
                return $"Qatari Riyal {amount:#,##0.00}";
            }
        }

        private static void DrawSummaryLine(
            PdfGraphics g, string label, string value,
            float x, float y, float labelW, float colonW, float valW, float h,
            PdfFont fLabel, PdfFont fVal, PdfBrush labelBrush, PdfBrush valBrush, PdfStringFormat fmt)
        {
            g.DrawString(label, fLabel, labelBrush, new RectangleF(x, y, labelW, h), fmt);
            g.DrawString(":", fLabel, labelBrush, new RectangleF(x + labelW, y, colonW, h), fmt);
            g.DrawString(value, fVal, valBrush, new RectangleF(x + labelW + colonW, y, valW, h), fmt);
        }

        private static void DrawRoundedRect(PdfGraphics g, PdfBrush brush, PdfPen pen, float x, float y, float w, float h, float r)
        {
            float d = r * 2f;
            PdfPath path = new PdfPath();
            path.AddArc(x, y, d, d, 180, 90);
            path.AddArc(x + w - d, y, d, d, 270, 90);
            path.AddArc(x + w - d, y + h - d, d, d, 0, 90);
            path.AddArc(x, y + h - d, d, d, 90, 90);
            path.CloseFigure();

            if (brush != null && pen != null)
                g.DrawPath(pen, brush, path);
            else if (brush != null)
                g.DrawPath(brush, path);
            else if (pen != null)
                g.DrawPath(pen, path);
        }
    }
}
