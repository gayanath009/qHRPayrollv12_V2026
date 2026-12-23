using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using Microsoft.AspNetCore.Mvc;
using qHRM.Areas.Payroll.Data;
using qHRM.Areas.Payroll.Models;
using Syncfusion.Drawing;
using System.Data;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Authorization;
using qHRM.Areas.Payroll.Reports;
using Microsoft.AspNetCore.Http;
using AspNetCore.Reporting;
using qHRM.SharedSysFuncs;
using qHRM.Areas.General.Data;
using qHRM.Data;
using qHRM.Models;
using Microsoft.AspNetCore.Identity.UI.Services;
using qHRM.Area.Config;
using System.Threading.Tasks;
using qHRM.Areas.Employee.Data;
using qHRM.Areas.Notify.Data;
using qHRM.Areas.Notify.Models;

namespace qHRM.Areas.Payroll.Controllers
{
    [Area("Payroll")]
    [Authorize]
    public class HrSalSlipController : Controller
    {
        private readonly PayrollContext _payrollContext;
        private readonly OrganizationContext _organizationContext;
        private readonly IWebHostEnvironment _webHostEnvironment;
        private readonly IHostingEnvironment _host;
        private readonly SysConfigContext _sysConfig;
        private readonly EmployeeContext _empContext;
        private readonly NotifyContext _notifyContext;
        private readonly DashboardContext _dashboardContext;

        public HrSalSlipController(PayrollContext payrollContext
                                        , OrganizationContext organizationContext
                                        , IHostingEnvironment host
                                        , IWebHostEnvironment webHostEnvironment
                                        , DashboardContext dashboardContext
                                        , IEmailSender emailSender
                                        , SysConfigContext sysConfig
                                        , EmployeeContext empContext
                                        , NotifyContext notifyContext)
        {
            _payrollContext = payrollContext;
            _organizationContext = organizationContext;
            _host = host;
            _webHostEnvironment = webHostEnvironment;
            _dashboardContext = dashboardContext;
            _sysConfig = sysConfig;
            _empContext = empContext;
            _notifyContext = notifyContext;
        }

        Color gray = Color.FromArgb(255, 224, 224, 224);
        Color black = Color.FromArgb(255, 0, 0, 0);
        Color white = Color.FromArgb(255, 255, 255, 255);
        Color violet = Color.FromArgb(255, 151, 108, 174);

        public partial class Month
        {
            public int value { get; set; }
            public string text { get; set; }
        }
        public partial class Year
        {
            public int value { get; set; }
            public string text { get; set; }
        }
        public IActionResult Index()
        {
            try
            {
                // No Access Granted
                if (HttpContext.Session.GetString("SLRY_SHT") == null)                
                    return RedirectToPage("/Account/Login", new { area = "Identity" });               

                    List<Month> lstMonth = new List<Month>();
                    List<Year> lstYear = new List<Year>();
                    //Year
                    for (int i = DateTime.Now.Year; i >= DateTime.Now.AddYears(-10).Year; i--)
                    {
                        Year _objYr = new Year { value = i, text = i.ToString() };
                        lstYear.Add(_objYr);
                    }
                    //Month
                    for (int i = 1; i <= 12; i++)
                    {
                        Month _objMn = new Month { value = i, text = new DateTime(DateTime.Now.Year, i, 1).ToString("MMMM") };
                        lstMonth.Add(_objMn);
                    }

                    ViewBag.lstMonth = lstMonth;
                    ViewBag.lstYear = lstYear;

                    HrPrSlryPrcHdr slryPrcHdr = _payrollContext.GetLstSlryPrcHdr((int)HttpContext.Session.GetInt32("userEntId"));
                    if (slryPrcHdr == null)
                    {
                        var prConfig = _payrollContext.GetActiveHrPrConfig();
                        lstYear.Add(new Year { value = prConfig.SlryPrcStYear, text = prConfig.SlryPrcStYear.ToString() });
                        lstMonth.Add(new Month { value = prConfig.SlryPrcStMonth, text = new DateTime(prConfig.SlryPrcStYear, prConfig.SlryPrcStMonth, 1).ToString("MMMM") });
                    }
                    else
                    {
                        int entId = (int)HttpContext.Session.GetInt32("userEntId");
                        ViewBag.DataSource = _payrollContext.GetSalaryDtl(entId, "_paysheet", 0, slryPrcHdr.EftMonth, slryPrcHdr.EftYear);
                    }

                    ViewBag.lstMonth = lstMonth;
                    ViewBag.lstYear = lstYear;
                    ViewBag.IsWfApproved = (slryPrcHdr != null && slryPrcHdr.WfStat == "Approved");
                    ViewBag.WfStat = slryPrcHdr?.WfStat ?? "Draft";
                    ViewBag.SelectedMonth = slryPrcHdr.EftMonth;
                    ViewBag.SelectedYear = slryPrcHdr.EftYear;
                    return View();
            }
            catch (Exception)
            {
                throw;
            }
        }

        public IActionResult EmailSlrySlipIndex()
        {
            try
            {
                // No Access Granted
                if (HttpContext.Session.GetString("SLRY_SHT") == null)
                    return RedirectToPage("/Account/Login", new { area = "Identity" });

                int entId = (int)(HttpContext.Session.GetInt32("userEntId") ?? 1);
                HrPrSlryPrcHdr slryPrcHdr = _payrollContext.GetLstSlryPrcHdr(entId);
                int selYear = slryPrcHdr != null ? slryPrcHdr.EftYear : DateTime.Today.Year;
                int selMonth = slryPrcHdr != null ? slryPrcHdr.EftMonth : DateTime.Today.Month;

                // 1. In the period always year dropdown restricted to this year (2026) only
                List<Year> lstYear = new List<Year>
                {
                    new Year { value = selYear, text = selYear.ToString() }
                };

                // 2. In the period, always shows the current working month only
                List<Month> lstMonth = new List<Month>
                {
                    new Month { value = selMonth, text = new DateTime(selYear, selMonth, 1).ToString("MMMM") }
                };

                ViewBag.lstMonth = lstMonth;
                ViewBag.lstYear = lstYear;
                ViewBag.IsWfApproved = (slryPrcHdr != null && slryPrcHdr.WfStat == "Approved");
                ViewBag.WfStat = slryPrcHdr?.WfStat ?? "Draft";
                ViewBag.SelectedMonth = selMonth;
                ViewBag.SelectedYear = selYear;
                ViewBag.DataSource = _payrollContext.GetSlrySlipSndMail("#", 0, selMonth, selYear);

                return View();
            }
            catch (Exception)
            {
                throw;
            }
        }

        [AcceptVerbs("GET", "POST")]
        public async Task<IActionResult> GenerateAllPaySlps(int efYr, int efMnt, string empIds = null)
        {
            try
            {
                int entId = (int)(HttpContext.Session.GetInt32("userEntId") ?? 1);
                string folderName = $"{efYr}-{efMnt:D2}";
                var wfHdr = _payrollContext.GetTopSalaryHeader(entId, efYr, efMnt);
                if (wfHdr == null || wfHdr.WfStat != "Approved")
                {
                    return Json(new { ok = false, message = "Payslip generation is disabled until the Salary Process receives final approval." });
                }
                string targetDir = Path.Combine(_webHostEnvironment.WebRootPath, "attach", "empPaySlip", folderName);
                if (!Directory.Exists(targetDir))
                {
                    Directory.CreateDirectory(targetDir);
                }

                var mailEmps = _payrollContext.GetSlrySlipSndMail("#", 0, efMnt, efYr)?.ToList() ?? new List<PayrollContext.HrPrSlrySndEmailvView>();
                var allSalarySlips = _payrollContext.GetSlryDtlByEmpSysIds(entId, "_paysheet", "", 0, efMnt, efYr)?.ToList() ?? new List<PrSalarySheetView>();

                if (!allSalarySlips.Any())
                {
                    return Json(new { ok = false, message = $"No processed salary records found for {new DateTime(efYr, efMnt, 1):MMMM yyyy}." });
                }

                int generatedCount = 0;
                string slryYrMnt = new DateTime(efYr, efMnt, 1).ToString("MMMM yyyy");

                var targetEmpSysIds = mailEmps.Any()
                    ? mailEmps.Select(m => m.EmpSysId).Distinct().ToList()
                    : allSalarySlips.Select(s => s.Emp_Sys_Id).Distinct().ToList();

                if (!string.IsNullOrWhiteSpace(empIds))
                {
                    var filterIds = Array.ConvertAll(empIds.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries), int.Parse).ToHashSet();
                    targetEmpSysIds = targetEmpSysIds.Where(id => filterIds.Contains(id)).ToList();
                }

                foreach (var empSysId in targetEmpSysIds)
                {
                    var slip = allSalarySlips.FirstOrDefault(s => s.Emp_Sys_Id == empSysId);
                    if (slip == null) continue;

                    var empGenInfo = _empContext.GetEmpGenInfoByEmpSysId(empSysId);
                    string password = !string.IsNullOrWhiteSpace(empGenInfo?.PmtId) ? empGenInfo.PmtId.Trim() : null;
                    var metaMap = BuildPaySlipMetaMap(new[] { slip }, efYr, efMnt, empGenInfo);

                    byte[] pdfBytes = PaySlipPdfReport.GeneratePaySlipPdf(
                        new[] { slip },
                        _webHostEnvironment.WebRootPath,
                        slryYrMnt,
                        password,
                        metaMap);

                    string fileName = $"PaySlip_{slip.Emp_Id}_{folderName}.pdf";
                    string filePath = Path.Combine(targetDir, fileName);
                    await System.IO.File.WriteAllBytesAsync(filePath, pdfBytes);

                    generatedCount++;
                }

                return Json(new { ok = true, count = generatedCount, folder = folderName, message = $"Completed generating {generatedCount} salary slip(s) in folder wwwroot\\attach\\empPaySlip\\{folderName}." });
            }
            catch (Exception ex)
            {
                return Json(new { ok = false, message = "Error generating salary slips: " + ex.Message });
            }
        }

        [AcceptVerbs("GET", "POST")]
        public async Task<IActionResult> SendPaySlps(int efYr, int efMnt, string empIds)
        {
            try
            {
                int entId = (int)(HttpContext.Session.GetInt32("userEntId") ?? 1);
                var wfHdr = _payrollContext.GetTopSalaryHeader(entId, efYr, efMnt);
                if (wfHdr == null || wfHdr.WfStat != "Approved")
                {
                    return Json(new { ok = false, data = "error", message = "Payslip emailing is disabled until the Salary Process receives final approval." });
                }

                var summary = await SendPaySlipLoop(efYr, efMnt, empIds, entId);
                var data = _payrollContext.GetSlrySlipSndMail("#", 0, efMnt, efYr);
                string msg = $"Sent: {summary.Sent}, Failed: {summary.Failed}" +
                             (summary.NoEmail > 0 ? $", No Email: {summary.NoEmail}" : "") +
                             (summary.NoAttachment > 0 ? $", Missing Slip: {summary.NoAttachment}" : "");

                return Json(new
                {
                    ok = summary.Ok,
                    data = data,
                    sentCount = summary.Sent,
                    failedCount = summary.Failed,
                    noEmailCount = summary.NoEmail,
                    noAttachmentCount = summary.NoAttachment,
                    message = summary.Ok ? msg : (summary.ErrorMessage ?? "Email configuration error.")
                });
            }
            catch (Exception ex)
            {
                return Json(new { ok = false, data = ex.Message, message = "error" });
            }
        }

        public async Task<(bool Ok, int Sent, int Failed, int NoEmail, int NoAttachment, string ErrorMessage)> SendPaySlipLoop(int efYr, int efMnt, string empIds, int entId = 1)
        {
            int sent = 0, failed = 0, noEmail = 0, noAttachment = 0;

            try
            {
                var (cfg, resolvedFrom, decryptedPwd) = _sysConfig.GetResolvedEmailConfig();
                if (cfg == null || string.IsNullOrWhiteSpace(resolvedFrom))
                {
                    return (false, 0, 0, 0, 0, "SMTP email configuration is missing in System Config.");
                }

                string monthName = new DateTime(efYr, efMnt, 1).ToString("MMMM");
                string slryYrMnt = $"{monthName} {efYr}";
                string _sbjct = $"Salary Slip - Month of {slryYrMnt}";
                string folderName = $"{efYr}-{efMnt:D2}";
                string folderDir = Path.Combine(_webHostEnvironment.WebRootPath, "attach", "empPaySlip", folderName);
                if (!Directory.Exists(folderDir))
                {
                    Directory.CreateDirectory(folderDir);
                }

                int[] empSysIds = Array.ConvertAll(empIds.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries), int.Parse);
                if (empSysIds.Length == 0)
                {
                    return (true, 0, 0, 0, 0, null);
                }

                List<PrSalarySheetView> cachedSlips = null;
                var readyItems = new List<SysConfigContext.BatchEmailItem>();
                object dbLock = new object();

                void PersistNotification(int empSysId, int deliveryStatus)
                {
                    var ntf = new NtfNotification
                    {
                        NtfTypRefId = 5,
                        ReqId = 0,
                        EmpSysId = empSysId,
                        Subject = _sbjct,
                        PushReadStat = false,
                        IsActionTaken = false,
                        IsActionTakenBy = 0,
                        CrtDateTime = DateTime.Today,
                        EftMnth = efMnt,
                        EftYr = efYr,
                        MsgId = 0,
                        IsDelivered = deliveryStatus
                    };

                    lock (dbLock)
                    {
                        var objNtf = _notifyContext.GetSlrySlipEmailNotify(ntf);
                        if (objNtf == null)
                            _notifyContext.AddSlrySlipEmailNotify(ntf);
                        else
                        {
                            objNtf.IsDelivered = deliveryStatus;
                            _notifyContext.UpdateSlrySlipEmailNotify(objNtf);
                        }
                    }
                }

                // 1. Prepare email payloads and auto-generate any missing PDFs in one pass
                foreach (var itm in empSysIds.Distinct())
                {
                    var objEmp = _empContext.GetEmpGenInfoByEmpSysId(itm);
                    if (objEmp == null) continue;

                    var objJbAsg = _empContext.GetCurrentAssignment(itm);
                    string _toEmail = objJbAsg?.OfcEmail?.Trim();

                    if (string.IsNullOrWhiteSpace(_toEmail))
                    {
                        noEmail++;
                        PersistNotification(itm, 3); // No Email Address
                        continue;
                    }

                    string fileName = $"PaySlip_{objEmp.EmpId}_{folderName}.pdf";
                    string filePath = Path.Combine(folderDir, fileName);
                    if (!System.IO.File.Exists(filePath))
                    {
                        string altFile = Path.Combine(folderDir, $"PaySlip_{objEmp.EmpId}_{efYr}-{efMnt}.pdf");
                        if (System.IO.File.Exists(altFile))
                        {
                            filePath = altFile;
                        }
                        else
                        {
                            cachedSlips ??= _payrollContext.GetSlryDtlByEmpSysIds(entId, "_paysheet", "", 0, efMnt, efYr)?.ToList() ?? new List<PrSalarySheetView>();
                            var slip = cachedSlips.FirstOrDefault(s => s.Emp_Sys_Id == itm);
                            if (slip != null)
                            {
                                string password = !string.IsNullOrWhiteSpace(objEmp.PmtId) ? objEmp.PmtId.Trim() : null;
                                var metaMap = BuildPaySlipMetaMap(new[] { slip }, efYr, efMnt, objEmp);
                                byte[] pdfBytes = PaySlipPdfReport.GeneratePaySlipPdf(new[] { slip }, _webHostEnvironment.WebRootPath, slryYrMnt, password, metaMap);
                                await System.IO.File.WriteAllBytesAsync(filePath, pdfBytes);
                            }
                        }
                    }

                    if (!System.IO.File.Exists(filePath))
                    {
                        noAttachment++;
                        PersistNotification(itm, 2); // No Attachment Found
                        continue;
                    }

                    string _msg = $"<font face=tahoma size=2>Dear {objEmp.FirstName},</font></br></br>" +
                                  $"<font face=tahoma size=2>Kindly find the attached Salary Slip for the month of {slryYrMnt}.</br>" +
                                  $"You may use your Qatari ID number as the password to open the attached document.</font></br></br>" +
                                  $"<font face=Verdana size=2><b>qHR System</b></font></br></br>" +
                                  $"<font face=tahoma size=1>This is system generated email. Do not reply.</font>";

                    readyItems.Add(new SysConfigContext.BatchEmailItem
                    {
                        Id = itm,
                        To = _toEmail,
                        Subject = _sbjct,
                        Body = _msg,
                        Attachment = filePath
                    });
                }

                if (readyItems.Count == 0)
                {
                    return (true, sent, failed, noEmail, noAttachment, null);
                }

                // Helper to dispatch a list via warm PowerShell batch chunks (2 concurrent workers x 20-item chunks)
                async Task DispatchViaPowerShellBatchesAsync(List<SysConfigContext.BatchEmailItem> batchList)
                {
                    int chunkSize = 20;
                    var chunks = new List<List<SysConfigContext.BatchEmailItem>>();
                    for (int i = 0; i < batchList.Count; i += chunkSize)
                    {
                        chunks.Add(batchList.GetRange(i, Math.Min(chunkSize, batchList.Count - i)));
                    }

                    using var sem = new System.Threading.SemaphoreSlim(Math.Min(2, chunks.Count));
                    var tasks = chunks.Select(async chunk =>
                    {
                        await sem.WaitAsync();
                        try
                        {
                            var resMap = await Task.Run(() => SysConfigContext.SendBatchViaWindowsPowerShell(
                                cfg.Server, cfg.Port > 0 ? cfg.Port : 587, cfg.ServiceAcct, decryptedPwd, resolvedFrom, chunk));

                            foreach (var item in chunk)
                            {
                                int st = resMap.TryGetValue(item.Id, out int v) ? v : 0;
                                if (st == 1) System.Threading.Interlocked.Increment(ref sent);
                                else System.Threading.Interlocked.Increment(ref failed);
                                PersistNotification(item.Id, st);
                            }
                        }
                        finally
                        {
                            sem.Release();
                        }
                    });

                    await Task.WhenAll(tasks);
                }

                // 2. If PowerShell fallback is already known to be required for this SMTP server, use warm batch dispatch directly
                if (SysConfigContext.PreferPowerShellFallback)
                {
                    await DispatchViaPowerShellBatchesAsync(readyItems);
                    return (true, sent, failed, noEmail, noAttachment, null);
                }

                // 3. Probe the first email with .NET SmtpClient to verify direct SMTP works (avoids repeating failed attempts across all items)
                var firstItem = readyItems[0];
                bool switchedToPowerShell = false;
                using (var probeClient = _sysConfig.CreateSmtpClient(cfg, decryptedPwd))
                {
                    int probeRes = await _sysConfig.SendWithClientAsync(
                        probeClient, cfg, resolvedFrom, decryptedPwd,
                        firstItem.To, firstItem.Subject, firstItem.Body, firstItem.Attachment,
                        allowFallback: true);

                    if (probeRes == 1) sent++;
                    else failed++;
                    PersistNotification(firstItem.Id, probeRes);

                    if (SysConfigContext.PreferPowerShellFallback)
                    {
                        switchedToPowerShell = true;
                    }
                }

                if (readyItems.Count == 1)
                {
                    return (true, sent, failed, noEmail, noAttachment, null);
                }

                var remaining = readyItems.Skip(1).ToList();

                if (switchedToPowerShell)
                {
                    await DispatchViaPowerShellBatchesAsync(remaining);
                    return (true, sent, failed, noEmail, noAttachment, null);
                }

                // 4. Direct .NET SmtpClient succeeded: dispatch remaining emails across up to 4 parallel warm-connection workers
                int workerCount = Math.Min(4, remaining.Count);
                var queue = new System.Collections.Concurrent.ConcurrentQueue<SysConfigContext.BatchEmailItem>(remaining);
                var workers = new Task[workerCount];

                for (int w = 0; w < workerCount; w++)
                {
                    workers[w] = Task.Run(async () =>
                    {
                        System.Net.Mail.SmtpClient workerClient = null;
                        int sentOnConn = 0;
                        try
                        {
                            workerClient = _sysConfig.CreateSmtpClient(cfg, decryptedPwd);
                            while (queue.TryDequeue(out var item))
                            {
                                if (sentOnConn >= 25)
                                {
                                    workerClient?.Dispose();
                                    workerClient = _sysConfig.CreateSmtpClient(cfg, decryptedPwd);
                                    sentOnConn = 0;
                                }

                                int res = await _sysConfig.SendWithClientAsync(
                                    workerClient, cfg, resolvedFrom, decryptedPwd,
                                    item.To, item.Subject, item.Body, item.Attachment,
                                    allowFallback: false);

                                if (res == 0)
                                {
                                    // Reconnect once on transient SMTP error
                                    workerClient?.Dispose();
                                    workerClient = _sysConfig.CreateSmtpClient(cfg, decryptedPwd);
                                    sentOnConn = 0;
                                    res = await _sysConfig.SendWithClientAsync(
                                        workerClient, cfg, resolvedFrom, decryptedPwd,
                                        item.To, item.Subject, item.Body, item.Attachment,
                                        allowFallback: true);
                                }

                                sentOnConn++;
                                if (res == 1) System.Threading.Interlocked.Increment(ref sent);
                                else System.Threading.Interlocked.Increment(ref failed);
                                PersistNotification(item.Id, res);
                            }
                        }
                        finally
                        {
                            workerClient?.Dispose();
                        }
                    });
                }

                await Task.WhenAll(workers);
                return (true, sent, failed, noEmail, noAttachment, null);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[PAYSLIP BATCH ERROR]: {ex.Message}");
                return (false, sent, failed, noEmail, noAttachment, ex.Message);
            }
        }

        public JsonResult PaySlpsSndStat(int efYr, int efMnt)
        {
            var data = _payrollContext.GetSlrySlipSndMail("#", 0, efMnt, efYr);
            return Json(new { ok = true, data = data, message = "ok" });
        }

        private const int MyPayslipCutoffYear = 2026;
        private const int MyPayslipCutoffMonth = 11;

        public IActionResult EmpViewIndex()
        {
            try
            {
                if (HttpContext.Session.GetInt32("userID") == null ||
                    HttpContext.Session.GetString("SLRY_MYSLP") == null)
                {
                    return RedirectToPage("/Account/Login", new { area = "Identity" });
                }

                int entId = HttpContext.Session.GetInt32("userEntId") ?? 1;
                int empSysId = HttpContext.Session.GetInt32("userEmpSysId") ?? 0;

                var empInfo = empSysId > 0 ? _empContext.GetEmpGenInfoByEmpSysId(empSysId) : null;
                var periods = empSysId > 0
                    ? _payrollContext.GetEmployeeAvailablePayslipPeriods(empSysId, entId, MyPayslipCutoffYear, MyPayslipCutoffMonth)
                    : new List<PayrollContext.EmployeePayslipPeriodView>();

                ViewBag.EmpId = empInfo?.EmpId ?? "";
                ViewBag.EmpName = empInfo != null
                    ? $"{empInfo.FirstName} {empInfo.LastName}".Trim()
                    : (HttpContext.Session.GetString("userName") ?? "");
                ViewBag.HasQidPassword = !string.IsNullOrWhiteSpace(empInfo?.PmtId);
                ViewBag.Years = periods.Select(p => p.EftYear).Distinct().OrderByDescending(y => y).ToList();

                return View(periods);
            }
            catch (Exception)
            {
                throw;
            }
        }

        [HttpGet]
        public IActionResult DownloadMyPaySlip(int year, int month)
        {
            try
            {
                if (HttpContext.Session.GetInt32("userID") == null ||
                    HttpContext.Session.GetString("SLRY_MYSLP") == null)
                {
                    return RedirectToPage("/Account/Login", new { area = "Identity" });
                }

                // Enforce November 2026+ cutoff
                if (year < MyPayslipCutoffYear || (year == MyPayslipCutoffYear && month < MyPayslipCutoffMonth) || month < 1 || month > 12)
                {
                    return BadRequest("Payslips are available starting from November 2026.");
                }

                // Strictly self-only: always resolve employee from authenticated session
                int entId = HttpContext.Session.GetInt32("userEntId") ?? 1;
                int empSysId = HttpContext.Session.GetInt32("userEmpSysId") ?? 0;
                if (empSysId <= 0)
                {
                    return Forbid();
                }

                // Verify period is Approved or Closed
                var wfHdr = _payrollContext.GetTopSalaryHeader(entId, year, month);
                if (wfHdr == null || (wfHdr.WfStat != "Approved" && wfHdr.PrcStat != 3))
                {
                    return BadRequest("The payslip for the requested period is not available yet.");
                }

                var empInfo = _empContext.GetEmpGenInfoByEmpSysId(empSysId);
                var allSlips = _payrollContext.GetSlryDtlByEmpSysIds(entId, "_paysheet", empSysId.ToString(), 0, month, year);
                var slip = allSlips?.FirstOrDefault(s => s.Emp_Sys_Id == empSysId);
                if (slip == null)
                {
                    return NotFound("No salary slip record was found for the selected period.");
                }

                string slryYrMnt = new DateTime(year, month, 1).ToString("MMMM yyyy", System.Globalization.CultureInfo.InvariantCulture);
                string password = !string.IsNullOrWhiteSpace(empInfo?.PmtId) ? empInfo.PmtId.Trim() : null;
                var metaMap = BuildPaySlipMetaMap(new[] { slip }, year, month, empInfo);

                byte[] pdfBytes = PaySlipPdfReport.GeneratePaySlipPdf(
                    new[] { slip },
                    _webHostEnvironment.WebRootPath,
                    slryYrMnt,
                    password,
                    metaMap);

                string fileName = $"PaySlip_{slip.Emp_Id}_{year}-{month:D2}.pdf";
                return File(pdfBytes, "application/pdf", fileName);
            }
            catch (Exception ex)
            {
                return StatusCode(500, "Unable to generate payslip: " + ex.Message);
            }
        }

        [HttpGet]
        public JsonResult GetPaySheet(int eftMnt, int eftYr)
        {
            try
            {
                int entId = (int)(HttpContext.Session.GetInt32("userEntId") ?? 1);
                var slryPrcHdr = _payrollContext.GetTopSalaryHeader(entId, eftYr, eftMnt);
                bool isWfApproved = (slryPrcHdr != null && slryPrcHdr.WfStat == "Approved");
                var _list = _payrollContext.GetSalaryDtl(entId, "_paysheet", 0, eftMnt, eftYr);

                if (_list.Count() > 0)
                    return Json(new { ok = true, data = _list, isWfApproved = isWfApproved, message = "ok" });
                else
                {
                    List<PrSalarySheetView> temp = new List<PrSalarySheetView>
                    {
                        new PrSalarySheetView {
                        Index = 0,
                        Department = "No Records Found",
                        Emp_Sys_Id = 0,
                        Emp_Id = "",
                        Full_Name = "No Records Found",
                        Designation = "",
                        BasicSalary = 0,
                        HouseRent = 0,
                        Transport = 0,
                        Position = 0,
                        ProjectAllowance = 0,
                        Incentives = 0,
                        Mobile = 0,
                        Overtime = 0,
                        MedicalAllowance = 0,
                        BonusAmt = 0,
                        OthrAlwnc = 0,
                        OthrPmt = 0,
                        GrossSalary = 0,
                        SalaryAdvance = 0,
                        StaffLoans = 0,
                        NoPay = 0,
                        OthrRcvryAmt = 0,
                        TotalDeductions = 0,
                        NtSlry = 0,
                        PmtMod = 0,
                        PmtModTxt = "",
                        BnkAmt = 0,
                        CshAmt = 0,
                        RecStat = 1,
                        BnkAcct = "",
                        PrcId = 0,
                        PrcLogId = 0
                        }
                    };
                    return Json(new { ok = false, data = temp, isWfApproved = isWfApproved, message = "ok" });
                }
            }
            catch (Exception ex)
            {
                return Json(new { ok = false, data = ex.Message, message = "failed" });
            }
        }

        [HttpGet]
        public JsonResult GetPaySlipByEmp(int eftMnt, int eftYr )
        {
            try
            {
                int entId = (int)HttpContext.Session.GetInt32("userEntId");
                int EmpSysId = (int)HttpContext.Session.GetInt32("userEmpSysId");
                var _list = _payrollContext.GetSalaryDtl(entId, "_paysheet", 0, eftMnt, eftYr).Where(x => x.Emp_Sys_Id == EmpSysId);

                if (_list.Count() > 0)
                    return Json(new { ok = true, data = _list, message = "ok" });
                else
                {
                    List<PrSalarySheetView> temp = new List<PrSalarySheetView>
                    {
                        new PrSalarySheetView {
                        Index = 0,
                        Department = "No Records Found",
                        Emp_Sys_Id = 0,
                        Emp_Id = "",
                        Full_Name = "No Records Found",
                        Designation = "",
                        BasicSalary = 0,
                        HouseRent = 0,
                        Transport = 0,
                        Position = 0,
                        ProjectAllowance = 0,
                        Incentives = 0,
                        Mobile = 0,
                        Overtime = 0,
                        MedicalAllowance = 0,
                        BonusAmt = 0,
                        OthrAlwnc = 0,
                        OthrPmt = 0,
                        GrossSalary = 0,
                        SalaryAdvance = 0,
                        StaffLoans = 0,
                        NoPay = 0,
                        OthrRcvryAmt = 0,
                        TotalDeductions = 0,
                        NtSlry = 0,
                        PmtMod = 0,
                        PmtModTxt = "",
                        BnkAmt = 0,
                        CshAmt = 0,
                        RecStat = 1,
                        BnkAcct = "",
                        PrcId = 0,
                        PrcLogId = 0
                        }
                    };
                    return Json(new { ok = false, data = temp, message = "failed" });
                }
            }
            catch (Exception ex)
            {
                return Json(new { ok = false, data = ex.Message, message = "failed" });
            }
        }

        [HttpPost]
        public IActionResult PrintPaySlip(PrSalarySheetView obj)
        {
            try
            {
                int entId = (int)(HttpContext.Session.GetInt32("userEntId") ?? 1);
                var wfHdr = _payrollContext.GetTopSalaryHeader(entId, obj.EftYr, obj.EftMnt);
                if (wfHdr == null || wfHdr.WfStat != "Approved")
                {
                    return BadRequest("Payslip printing is disabled until the Salary Process receives final approval.");
                }
                var ds = _payrollContext.GetSlryDtlByEmpSysIds(entId, "_paysheet", obj.Emp_Id, 0, obj.EftMnt, obj.EftYr);
                var slryYrMnt = (obj.EftYr > 0 && obj.EftMnt > 0)
                    ? new DateTime(obj.EftYr, obj.EftMnt, 1).ToString("MMMM yyyy")
                    : DateTime.Today.ToString("MMMM yyyy");
                var metaMap = BuildPaySlipMetaMap(ds, obj.EftYr, obj.EftMnt);
                byte[] pdfBytes = PaySlipPdfReport.GeneratePaySlipPdf(ds, _webHostEnvironment.WebRootPath, slryYrMnt, null, metaMap);
                return File(pdfBytes, "application/pdf");
            }
            catch
            {
                throw;
            }
        }

        //[HttpPost]
        //public IActionResult PrintSlrySht(PrSalarySheetView obj)
        //{
        //    var cmp = _organizationContext.GetEntityByEntId((int)HttpContext.Session.GetInt32("userEntId"));
        //    var slryYrMnt = new DateTime(obj.EftYr, obj.EftMnt, 1).ToString("MMMM") + " - " + obj.EftYr.ToString();
        //    var dsSlryDtlVw = _payrollContext.GetSlryDtl((int)HttpContext.Session.GetInt32("userEntId"), "_paysheet", 0, obj.EftMnt, obj.EftYr);

        //    var ttl = dsSlryDtlVw.Sum(x => x.NtSlry);
        //    List<RptParam> dsRptParam = new List<RptParam> { new RptParam { prm1 = cmp.NameEng, prmTtl = "Salary Sheet for the Month of " + new DateTime(obj.EftYr, obj.EftMnt, 1).ToString("MMMM") + " - " + obj.EftYr.ToString(), prm2 = "Qatari Riyal " + NumberToWords.convert(Convert.ToInt32(ttl)), prm3 = "", prm4 = "", prm5 = 0 } };

        //    string mimetype1 = "";
        //    int extension1 = 1;
        //    var path1 = $"{this._webHostEnvironment.WebRootPath}\\Reports\\rptSlrySht.rdlc";
        //    //Dictionary<string, string> parameters1 = new Dictionary<string, string>();
        //    //parameters.Add("prmCmpName", cmp.NameEng);
        //    //parameters.Add("prmTitle", "Salary Sheet for the Month of " + new DateTime(obj.EftYr, obj.EftMnt, 1).ToString("MMMM") + " - " + obj.EftYr.ToString());
        //    //parameters.Add("prmTtlInWrd", "Qatari Riyal " + NumberToWords.convert(Convert.ToInt32(ttl)));

        //    LocalReport localReport1 = new LocalReport(path1);

        //    //Microsoft.Reporting.WinForms.LocalReport viewer = new Microsoft.Reporting.WinForms.LocalReport();

        //    localReport1.AddDataSource("dsSlryDtlVw", dsSlryDtlVw);
        //    localReport1.AddDataSource("dsRptParam", dsRptParam);

        //    var result = localReport1.Execute(RenderType.Pdf, extension1, null, mimetype1);


        //    return File(result.MainStream, "application/pdf");
        //}

        //[HttpPost]
        //public IActionResult PrintSlrySht(PrSalarySheetView obj)
        //{
        //    var cmp = _organizationContext.GetEntityByEntId((int)HttpContext.Session.GetInt32("userEntId"));
        //    var slryYrMnt = new DateTime(obj.EftYr, obj.EftMnt, 1).ToString("MMMM") + " - " + obj.EftYr.ToString();
        //    var dsSlryDtlVw = _payrollContext.GetSlryDtl((int)HttpContext.Session.GetInt32("userEntId"), "_paysheet", 0, obj.EftMnt, obj.EftYr);

        //    var path1 = $"{this._webHostEnvironment.WebRootPath}\\Reports\\TestSmry.rdlc";
        //    LocalReport localReport = new LocalReport(path1);

        //    var ttl = dsSlryDtlVw.Sum(x => x.NtSlry);
        //    //List<RptParam> dsRptParam = new List<RptParam> { new RptParam { prm1 = cmp.NameEng, prmTtl = "Monthly Salary Sheet Summary for the Month of  " + new DateTime(obj.EftYr, obj.EftMnt, 1).ToString("MMMM") + " - " + obj.EftYr.ToString(), prm2 = "Qatari Riyal " + NumberToWords.convert(Convert.ToInt32(ttl)), prm3 = "", prm4 = "", prm5 = 0 } };
        //    //Dictionary<string, string> parameters = new Dictionary<string, string>();
        //    //parameters.Add("prm1", cmp.NameEng);
        //    //parameters.Add("prmTtl", "Monthly Salary Sheet Summary for the Month of  " + new DateTime(obj.EftYr, obj.EftMnt, 1).ToString("MMMM") + " - " + obj.EftYr.ToString());
        //    //parameters.Add("prm2", "Qatari Riyal " + NumberToWords.convert(Convert.ToInt32(ttl)));
        //    //parameters.Add("prm3", "");
        //    //parameters.Add("prm4", "");
        //    //parameters.Add("prm5", "0");

        //    string mimetype1 = "";
        //    int extension1 = 1;

        //    localReport.AddDataSource("dsSlryShtSmry", dsSlryDtlVw);
        //    //localReport.AddDataSource("dsRptParamFl", dsRptParam);

        //    var result = localReport.Execute(RenderType.Pdf, extension1, null, mimetype1);
        //    //var result = localReport.Execute(RenderType.Pdf, extension1, parameters, mimetype1);

        //    return File(result.MainStream, "application/pdf");
        //}

        [HttpPost]
        [AcceptVerbs("GET", "POST")]
        public IActionResult PrintSlrySht(PrSalarySheetView obj)
        {
            try
            {
                int entId = (int)(HttpContext.Session.GetInt32("userEntId") ?? 1);
                var cmp = _organizationContext.GetEntityByEntId(entId);
                string compName = cmp?.NameEng ?? "Qatar Computer Services WLL";

                int efYr = obj.EftYr > 0 ? obj.EftYr : DateTime.Today.Year;
                int efMnt = obj.EftMnt > 0 ? obj.EftMnt : DateTime.Today.Month;

                var details = _payrollContext.GetSlryDtl(entId, "_paysheet", 0, efMnt, efYr);
                decimal intlAmt = details != null ? details.Where(y => y.InHouse).Sum(y => y.NtSlry) : 0;
                decimal otscdAmt = details != null ? details.Where(y => !y.InHouse).Sum(y => y.NtSlry) : 0;

                byte[] pdfBytes = SalarySheetSummaryPdfReport.GenerateReport(
                    compName,
                    efYr,
                    efMnt,
                    intlAmt,
                    otscdAmt,
                    _webHostEnvironment.WebRootPath);

                return File(pdfBytes, "application/pdf");
            }
            catch
            {
                throw;
            }
        }

        [HttpPost]
        public IActionResult PrintSlrySht_In(PrSalarySheetView obj)
        {
            return PrintStaffSalarySheet(obj, 0);
        }

        [HttpPost]
        public IActionResult PrintSlrySht_Out(PrSalarySheetView obj)
        {
            return PrintStaffSalarySheet(obj, 1);
        }

        [HttpPost]
        [AcceptVerbs("GET", "POST")]
        public IActionResult PrintStaffSalarySheet(PrSalarySheetView obj, int sctn = 2)
        {
            try
            {
                int entId = (int)(HttpContext.Session.GetInt32("userEntId") ?? 1);
                var cmp = _organizationContext.GetEntityByEntId(entId);
                string compName = cmp?.NameEng ?? "Qatar Computer Services WLL";

                int efYr = obj.EftYr > 0 ? obj.EftYr : DateTime.Today.Year;
                int efMnt = obj.EftMnt > 0 ? obj.EftMnt : DateTime.Today.Month;

                // Retrieve all employees for that month to compute correct internal & outsourced totals
                var allEmployees = _payrollContext.GetSlryDtl(entId, "_paysheet", 0, efMnt, efYr)?.ToList() ?? new List<PrSlryShtVw>();

                decimal intlAmt = allEmployees.Where(y => y.InHouse).Sum(y => y.NtSlry);
                decimal otscdAmt = allEmployees.Where(y => !y.InHouse).Sum(y => y.NtSlry);

                IEnumerable<PrSlryShtVw> displayEmployees;
                if (sctn == 0)
                {
                    // In-House Staff
                    displayEmployees = allEmployees.Where(y => y.InHouse).ToList();
                }
                else if (sctn == 1)
                {
                    // Outsourced Staff
                    displayEmployees = allEmployees.Where(y => !y.InHouse).ToList();
                }
                else
                {
                    // All Staff
                    displayEmployees = allEmployees;
                }

                byte[] pdfBytes = StaffSalarySheetPdfReport.GenerateReport(
                    compName,
                    efYr,
                    efMnt,
                    displayEmployees,
                    intlAmt,
                    otscdAmt,
                    sctn,
                    _webHostEnvironment.WebRootPath);

                return File(pdfBytes, "application/pdf");
            }
            catch
            {
                throw;
            }
        }

        [HttpPost]
        [AcceptVerbs("GET", "POST")]
        public IActionResult PrintDeptSalarySheet(PrSalarySheetView obj, int sctn = 2)
        {
            try
            {
                int entId = (int)(HttpContext.Session.GetInt32("userEntId") ?? 1);
                var cmp = _organizationContext.GetEntityByEntId(entId);
                string compName = cmp?.NameEng ?? "Qatar Computer Services WLL";

                int efYr = obj.EftYr > 0 ? obj.EftYr : DateTime.Today.Year;
                int efMnt = obj.EftMnt > 0 ? obj.EftMnt : DateTime.Today.Month;

                // Retrieve all employees for that month to compute correct internal & outsourced totals
                var allEmployees = _payrollContext.GetSlryDtl(entId, "_paysheet", 0, efMnt, efYr)?.ToList() ?? new List<PrSlryShtVw>();

                decimal intlAmt = allEmployees.Where(y => y.InHouse).Sum(y => y.NtSlry);
                decimal otscdAmt = allEmployees.Where(y => !y.InHouse).Sum(y => y.NtSlry);

                IEnumerable<PrSlryShtVw> displayEmployees;
                if (sctn == 0)
                {
                    // In-House Staff
                    displayEmployees = allEmployees.Where(y => y.InHouse).ToList();
                }
                else if (sctn == 1)
                {
                    // Outsourced Staff
                    displayEmployees = allEmployees.Where(y => !y.InHouse).ToList();
                }
                else
                {
                    // All Staff
                    displayEmployees = allEmployees;
                }

                byte[] pdfBytes = DepartmentSalarySheetPdfReport.GenerateReport(
                    compName,
                    efYr,
                    efMnt,
                    displayEmployees,
                    intlAmt,
                    otscdAmt,
                    sctn,
                    _webHostEnvironment.WebRootPath);

                return File(pdfBytes, "application/pdf");
            }
            catch
            {
                throw;
            }
        }

        public IActionResult PrintSlrySht_Sctn(PrSalarySheetView obj, int sctn) // sctn : 0 => Inhouse, sctn : 1 => OutSourced
        {
            return PrintStaffSalarySheet(obj, sctn);
        }

        [HttpPost]
        public IActionResult GetSlryShtExcel(PrSalarySheetView obj, int sctn = 2)
        {
            try
            {
                int entId = (int)(HttpContext.Session.GetInt32("userEntId") ?? 1);
                var cmp = _organizationContext.GetEntityByEntId(entId);
                string compName = cmp?.NameEng ?? "Qatar Computer Services WLL";

                int efYr = obj.EftYr > 0 ? obj.EftYr : DateTime.Today.Year;
                int efMnt = obj.EftMnt > 0 ? obj.EftMnt : DateTime.Today.Month;

                var allEmployees = _payrollContext.GetSlryDtl(entId, "_paysheet", 0, efMnt, efYr)?.ToList() ?? new List<PrSlryShtVw>();

                decimal intlAmt = allEmployees.Where(y => y.InHouse).Sum(y => y.NtSlry);
                decimal otscdAmt = allEmployees.Where(y => !y.InHouse).Sum(y => y.NtSlry);

                IEnumerable<PrSlryShtVw> displayEmployees;
                if (sctn == 0)
                    displayEmployees = allEmployees.Where(y => y.InHouse).ToList();
                else if (sctn == 1)
                    displayEmployees = allEmployees.Where(y => !y.InHouse).ToList();
                else
                    displayEmployees = allEmployees;

                byte[] excelBytes = StaffSalarySheetExcelReport.GenerateReport(
                    compName,
                    efYr,
                    efMnt,
                    displayEmployees,
                    intlAmt,
                    otscdAmt,
                    sctn);

                string fileName = $"SalarySheet_{efYr}_{efMnt}.xlsx";
                return File(excelBytes, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", fileName);
            }
            catch
            {
                throw;
            }
        }

        private Dictionary<int, PaySlipEmployeeMeta> BuildPaySlipMetaMap(
            IEnumerable<PrSalarySheetView> slips,
            int efYr,
            int efMnt,
            qHRM.Areas.Employee.Models.HrEmpGenInfo preloadedEmp = null)
        {
            var map = new Dictionary<int, PaySlipEmployeeMeta>();
            if (slips == null) return map;

            DateTime payDate = (efYr > 0 && efMnt > 0)
                ? new DateTime(efYr, efMnt, 1).AddMonths(1)
                : new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1).AddMonths(1);

            foreach (var slip in slips)
            {
                if (slip == null || slip.Emp_Sys_Id <= 0 || map.ContainsKey(slip.Emp_Sys_Id))
                    continue;

                var empInfo = (preloadedEmp != null && preloadedEmp.EmpSysId == slip.Emp_Sys_Id)
                    ? preloadedEmp
                    : _empContext.GetEmpGenInfoByEmpSysId(slip.Emp_Sys_Id);

                decimal lopDays = 0m;
                if (slip.NoPay > 0m && slip.GrossSalary > 0m)
                {
                    decimal dailyRate = slip.GrossSalary / 30m;
                    if (dailyRate > 0m)
                        lopDays = Math.Round(slip.NoPay / dailyRate, 1, MidpointRounding.AwayFromZero);
                }

                map[slip.Emp_Sys_Id] = new PaySlipEmployeeMeta
                {
                    QatarId = empInfo?.PmtId,
                    JoinedDate = empInfo?.JoinedDate,
                    IbanNo = !string.IsNullOrWhiteSpace(slip.BnkAcct) ? slip.BnkAcct.Trim() : null,
                    PayDate = payDate,
                    LopDays = lopDays,
                    PaidDays = Math.Max(0m, 30m - lopDays)
                };
            }

            return map;
        }
    }
}