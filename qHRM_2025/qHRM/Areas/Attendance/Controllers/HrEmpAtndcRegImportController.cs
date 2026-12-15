using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using qHRM.Areas.Attendance.Models;
using qHRM.Models;
using Syncfusion.XlsIO;

namespace qHRM.Areas.Attendance.Controllers
{
    [Area("Attendance")]
    [Authorize]
    public class HrEmpAtndcRegImportController : Controller
    {
        private readonly qHRMasterContext _hrmContext;
        private readonly ILogger<HrEmpAtndcRegImportController> _logger;

        public HrEmpAtndcRegImportController(
            qHRMasterContext hrmContext,
            ILogger<HrEmpAtndcRegImportController> logger)
        {
            _hrmContext = hrmContext;
            _logger = logger;
        }

        private bool HasPrivilege()
        {
            return HttpContext.Session.GetString("ATN_REGIMP") != null;
        }

        [HttpGet]
        public IActionResult Index()
        {
            if (!HasPrivilege())
                return RedirectToPage("/Account/Login", new { area = "Identity" });

            return View();
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [RequestSizeLimit(25 * 1024 * 1024)]
        public async Task<IActionResult> Upload(IFormFile excelFile, bool overwriteExisting = true)
        {
            if (!HasPrivilege())
                return Unauthorized(new { Success = false, ErrorMessage = "You do not have permission to import Attendance Regularization records." });

            var result = new AttendanceRegImportResultViewModel
            {
                OverwriteExisting = overwriteExisting,
                ImportedAt = DateTime.Now
            };

            if (excelFile == null || excelFile.Length == 0)
            {
                result.Success = false;
                result.ErrorMessage = "Please select a valid Excel (.xlsx or .xls) file to upload.";
                return Json(result);
            }

            string ext = Path.GetExtension(excelFile.FileName)?.ToLowerInvariant() ?? "";
            if (ext != ".xlsx" && ext != ".xls")
            {
                result.Success = false;
                result.ErrorMessage = "Unsupported file format. Please upload an Excel file (.xlsx or .xls).";
                return Json(result);
            }

            result.FileName = excelFile.FileName;
            int currentUserId = HttpContext.Session.GetInt32("userID") ?? 1;
            int currentUserEmpSysId = HttpContext.Session.GetInt32("userEmpSysId") ?? 1;

            try
            {
                // 1. Parse Excel rows using Syncfusion.XlsIO
                var parsedRows = new List<ParsedRegRow>();

                using (var stream = new MemoryStream())
                {
                    await excelFile.CopyToAsync(stream);
                    stream.Position = 0;

                    using (var excelEngine = new ExcelEngine())
                    {
                        IApplication application = excelEngine.Excel;
                        application.DefaultVersion = ext == ".xls" ? ExcelVersion.Excel97to2003 : ExcelVersion.Excel2016;
                        IWorkbook workbook = application.Workbooks.Open(stream, ExcelOpenType.Automatic);

                        if (workbook.Worksheets.Count == 0)
                        {
                            result.Success = false;
                            result.ErrorMessage = "The uploaded Excel workbook contains no worksheets.";
                            return Json(result);
                        }

                        IWorksheet sheet = workbook.Worksheets[0];
                        int lastRow = sheet.UsedRange.LastRow;
                        int lastCol = sheet.UsedRange.LastColumn;

                        if (lastRow < 2 || lastCol < 1)
                        {
                            result.Success = false;
                            result.ErrorMessage = "The uploaded Excel file has no data rows.";
                            return Json(result);
                        }

                        // Detect header row (Zoho Attendance Regularization exports place metadata in Rows 1-2 and headers in Row 3)
                        int headerRowIdx = -1;
                        Dictionary<string, int> headers = null;
                        int scanLimit = Math.Min(10, lastRow);

                        for (int r = 1; r <= scanLimit; r++)
                        {
                            var candidate = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                            for (int c = 1; c <= lastCol; c++)
                            {
                                string h = (sheet[r, c].DisplayText ?? sheet[r, c].Value ?? "").Trim();
                                if (!string.IsNullOrEmpty(h) && !candidate.ContainsKey(h))
                                {
                                    candidate[h] = c;
                                }
                            }

                            if (HasAnyHeader(candidate, "Employee Id", "Employee ID", "Emp Id", "Emp ID") &&
                                HasAnyHeader(candidate, "Attendance Day", "Attendance Date", "Date", "Start Date"))
                            {
                                headerRowIdx = r;
                                headers = candidate;
                                break;
                            }
                        }

                        if (headerRowIdx < 1 || headers == null)
                        {
                            result.Success = false;
                            result.ErrorMessage = "Excel format mismatch. Expected columns: Employee Id, Attendance Day, New Check-In, New Check-Out, Reason, Approval Status (please import the Attendance Regularization file exported from Zoho).";
                            return Json(result);
                        }

                        for (int r = headerRowIdx + 1; r <= lastRow; r++)
                        {
                            string empIdRaw = GetCellString(sheet, r, headers, "Employee Id", "Employee ID", "Emp Id", "Emp ID");
                            string empNameRaw = GetCellString(sheet, r, headers, "Employee Name", "Name");
                            DateTime? attDay = GetCellDate(sheet, r, headers, "Attendance Day", "Attendance Date", "Date", "Start Date");
                            TimeSpan? oldIn = GetCellTime(sheet, r, headers, "Old Check-In", "Actual In", "Actual Check-In");
                            TimeSpan? newIn = GetCellTime(sheet, r, headers, "New Check-In", "Requested In", "Req In");
                            TimeSpan? oldOut = GetCellTime(sheet, r, headers, "Old Check-Out", "Actual Out", "Actual Check-Out");
                            TimeSpan? newOut = GetCellTime(sheet, r, headers, "New Check-Out", "Requested Out", "Req Out");
                            string newHoursRaw = GetCellString(sheet, r, headers, "New Hours", "Total Hours", "Hours");
                            string reasonRaw = GetCellString(sheet, r, headers, "Reason", "Reason Category");
                            string descRaw = GetCellString(sheet, r, headers, "Description", "Reason Description", "Note");
                            string statusRaw = GetCellString(sheet, r, headers, "Approval Status", "Status");
                            string approverRaw = GetCellString(sheet, r, headers, "Approver", "Manager");
                            DateTime? approvalTime = GetCellDateTime(sheet, r, headers, "Approval Time", "Approved Time", "Approved Date");
                            DateTime? createdTime = GetCellDateTime(sheet, r, headers, "Created Time", "Added Time", "Created Date");

                            // Skip empty trailing rows
                            if (string.IsNullOrWhiteSpace(empIdRaw) &&
                                string.IsNullOrWhiteSpace(empNameRaw) &&
                                !attDay.HasValue &&
                                string.IsNullOrWhiteSpace(reasonRaw))
                            {
                                continue;
                            }

                            parsedRows.Add(new ParsedRegRow
                            {
                                RowNumber = r,
                                EmpIdRaw = empIdRaw,
                                EmpNameRaw = empNameRaw,
                                AttendanceDate = attDay,
                                OldCheckIn = oldIn,
                                NewCheckIn = newIn,
                                OldCheckOut = oldOut,
                                NewCheckOut = newOut,
                                NewHoursRaw = newHoursRaw,
                                ReasonRaw = reasonRaw,
                                DescriptionRaw = descRaw,
                                StatusRaw = statusRaw,
                                ApproverRaw = approverRaw,
                                ApprovalTime = approvalTime,
                                CreatedTime = createdTime
                            });
                        }
                    }
                }

                result.TotalRows = parsedRows.Count;
                if (parsedRows.Count == 0)
                {
                    result.Success = true;
                    return Json(result);
                }

                // 2. Load reference data from database
                var employees = await _hrmContext.HrEmpGenInfo
                    .AsNoTracking()
                    .Select(e => new
                    {
                        e.EmpSysId,
                        EmpId = (e.EmpId ?? "").Trim(),
                        FullName = ((e.FirstName ?? "") + " " + (e.LastName ?? "")).Trim()
                    })
                    .ToListAsync();

                var empByCode = new Dictionary<string, (int EmpSysId, string FullName)>(StringComparer.OrdinalIgnoreCase);
                foreach (var e in employees)
                {
                    if (!string.IsNullOrEmpty(e.EmpId) && !empByCode.ContainsKey(e.EmpId))
                    {
                        empByCode[e.EmpId] = (e.EmpSysId, e.FullName);
                    }
                }

                // Load reporting managers from active HR_EmpJobAssign for pending approvals
                var activeJobs = await _hrmContext.HrEmpJobAssign
                    .AsNoTracking()
                    .Where(j => j.WkStat == 1 && j.RptMngId.HasValue)
                    .Select(j => new { j.EmpSysId, j.RptMngId })
                    .ToListAsync();

                var rptMgrByEmp = new Dictionary<int, int?>();
                foreach (var j in activeJobs)
                {
                    rptMgrByEmp[j.EmpSysId] = j.RptMngId;
                }

                // Load existing HR_EmpAttendExp records within the date range of the uploaded Excel (+ buffer)
                var validDates = parsedRows.Where(x => x.AttendanceDate.HasValue).Select(x => x.AttendanceDate.Value.Date).ToList();
                var minDate = validDates.Any() ? validDates.Min().AddDays(-1) : DateTime.Today.AddMonths(-6);
                var maxDate = validDates.Any() ? validDates.Max().AddDays(1) : DateTime.Today.AddDays(1);

                var existingExps = await _hrmContext.HrEmpAttendExp
                    .Where(x => x.StDate >= minDate && x.StDate <= maxDate)
                    .ToListAsync();

                // Build per-month ReqNo sequence counters (REG-YYYYMM-####)
                var reqPrefixesNeeded = validDates
                    .Select(d => $"REG-{d:yyyyMM}-")
                    .Distinct()
                    .ToList();

                var nextSeqByPrefix = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                if (reqPrefixesNeeded.Any())
                {
                    var existingReqNos = await _hrmContext.HrEmpAttendExp
                        .AsNoTracking()
                        .Where(x => x.ReqNo != null && x.ReqNo.StartsWith("REG-"))
                        .Select(x => x.ReqNo)
                        .ToListAsync();

                    foreach (var pfx in reqPrefixesNeeded)
                    {
                        int maxSeq = 0;
                        foreach (var rn in existingReqNos)
                        {
                            if (rn.StartsWith(pfx, StringComparison.OrdinalIgnoreCase) &&
                                int.TryParse(rn.Substring(pfx.Length), out int seq) &&
                                seq > maxSeq)
                            {
                                maxSeq = seq;
                            }
                        }
                        nextSeqByPrefix[pfx] = maxSeq;
                    }
                }

                var pendingRowIdLinks = new List<(AttendanceRegImportRowResult RowResult, HrEmpAttendExp Entity)>();
                var approvedToSyncShift = new List<HrEmpAttendExp>();

                // 3. Process each Excel row
                foreach (var row in parsedRows)
                {
                    var rowResult = new AttendanceRegImportRowResult
                    {
                        RowNumber = row.RowNumber,
                        AttendanceDate = row.AttendanceDate.HasValue ? row.AttendanceDate.Value.ToString("yyyy-MM-dd") : "",
                        ReqInTime = row.NewCheckIn.HasValue ? FormatTime(row.NewCheckIn.Value) : "—",
                        ReqOutTime = row.NewCheckOut.HasValue ? FormatTime(row.NewCheckOut.Value) : "—",
                        ReasonCategory = string.IsNullOrWhiteSpace(row.ReasonRaw) ? "Other" : row.ReasonRaw.Trim(),
                        ExcelStatus = string.IsNullOrWhiteSpace(row.StatusRaw) ? "Waiting for approval" : row.StatusRaw.Trim()
                    };

                    // Extract Employee ID
                    string empId = ExtractEmpId(row.EmpIdRaw);
                    rowResult.EmpId = empId;

                    if (string.IsNullOrWhiteSpace(empId))
                    {
                        rowResult.ActionStatus = "Failed";
                        rowResult.Details = $"Could not extract Employee ID from '{row.EmpIdRaw}'.";
                        result.FailedCount++;
                        result.Rows.Add(rowResult);
                        continue;
                    }

                    if (!empByCode.TryGetValue(empId, out var empInfo))
                    {
                        rowResult.EmployeeName = row.EmpNameRaw;
                        rowResult.ActionStatus = "Failed";
                        rowResult.Details = $"Employee ID '{empId}' was not found in qHRM.";
                        result.FailedCount++;
                        result.Rows.Add(rowResult);
                        continue;
                    }
                    rowResult.EmployeeName = empInfo.FullName;

                    if (!row.AttendanceDate.HasValue)
                    {
                        rowResult.ActionStatus = "Failed";
                        rowResult.Details = "Missing or invalid Attendance Day.";
                        result.FailedCount++;
                        result.Rows.Add(rowResult);
                        continue;
                    }

                    DateTime attDate = row.AttendanceDate.Value.Date;
                    decimal? totalHours = ParseHours(row.NewHoursRaw, row.NewCheckIn, row.NewCheckOut);
                    rowResult.TotalHours = totalHours.HasValue ? $"{totalHours.Value:0.00} hrs" : "—";

                    // Map Approval Status -> (WfStatus, AprvdStatId, RecStat, WfStep)
                    var (wfStatus, aprvdStatId, recStat, wfStep) = MapApprovalStatus(row.StatusRaw);
                    rowResult.MappedStatus = wfStatus;

                    // Resolve Approver / Manager EmpSysId
                    int? approverEmpSysId = ResolveApproverEmpSysId(row.ApproverRaw, empByCode);
                    int? managerEmpSysId = approverEmpSysId ?? (rptMgrByEmp.TryGetValue(empInfo.EmpSysId, out var rm) ? rm : null);

                    string reasonCat = string.IsNullOrWhiteSpace(row.ReasonRaw) ? "Other" : Truncate(row.ReasonRaw.Trim(), 100);
                    string reasonDesc = string.IsNullOrWhiteSpace(row.DescriptionRaw) ? null : Truncate(row.DescriptionRaw.Trim(), 500);
                    string note = string.IsNullOrWhiteSpace(reasonDesc) ? reasonCat : Truncate($"{reasonCat} - {reasonDesc}", 250);
                    string aprvdRmks = null;
                    if (wfStatus == "Approved" || wfStatus == "Rejected")
                    {
                        aprvdRmks = string.IsNullOrWhiteSpace(row.ApproverRaw)
                            ? $"{wfStatus} (Imported from Excel)"
                            : Truncate($"Approver: {row.ApproverRaw.Trim()}", 250);
                    }

                    DateTime crtDt = row.CreatedTime ?? DateTime.Now;

                    // Check for existing duplicate record by (EmpSysId, StDate)
                    var existing = existingExps
                        .Where(x => x.EmpSysId == empInfo.EmpSysId && x.StDate.Date == attDate)
                        .OrderByDescending(x => x.RecStat)
                        .ThenByDescending(x => x.AtnExpId)
                        .FirstOrDefault();

                    if (existing != null)
                    {
                        rowResult.AtnExpId = existing.AtnExpId;
                        rowResult.ReqNo = existing.ReqNo;

                        string oldWf = NormalizeExistingStatus(existing.WfStatus, existing.AprvdStatId);
                        bool oldIsApproved = string.Equals(oldWf, "Approved", StringComparison.OrdinalIgnoreCase);
                        bool newIsApproved = string.Equals(wfStatus, "Approved", StringComparison.OrdinalIgnoreCase);

                        bool sameStatus = string.Equals(oldWf, wfStatus, StringComparison.OrdinalIgnoreCase);
                        bool sameTimes = existing.ReqInTime == row.NewCheckIn && existing.ReqOutTime == row.NewCheckOut;

                        if ((sameStatus && sameTimes) || !overwriteExisting)
                        {
                            rowResult.ActionStatus = "Skipped";
                            rowResult.Details = $"Already exists ({existing.ReqNo ?? "#" + existing.AtnExpId}, Status: {oldWf}) — skipped without duplicating.";
                            result.SkippedCount++;
                            result.Rows.Add(rowResult);
                            continue;
                        }

                        // Never downgrade an already-Approved qHRM record back to Pending
                        if (oldIsApproved && wfStatus == "Pending")
                        {
                            rowResult.ActionStatus = "Skipped";
                            rowResult.Details = $"Already Approved in qHRM ({existing.ReqNo ?? "#" + existing.AtnExpId}) — skipped (will not downgrade to Pending).";
                            result.SkippedCount++;
                            result.Rows.Add(rowResult);
                            continue;
                        }

                        // Update existing record
                        existing.ReqInTime = row.NewCheckIn ?? existing.ReqInTime;
                        existing.ReqOutTime = row.NewCheckOut ?? existing.ReqOutTime;
                        existing.ActualInTime = row.OldCheckIn ?? existing.ActualInTime;
                        existing.ActualOutTime = row.OldCheckOut ?? existing.ActualOutTime;
                        existing.TotalHours = totalHours ?? existing.TotalHours;
                        existing.ReasonCategory = reasonCat;
                        if (!string.IsNullOrWhiteSpace(reasonDesc)) existing.ReasonDescription = reasonDesc;
                        existing.Note = note;
                        existing.WfStatus = wfStatus;
                        existing.AprvdStatId = aprvdStatId;
                        existing.RecStat = recStat;
                        existing.WfStep = wfStep;
                        existing.ManagerEmpId = managerEmpSysId ?? existing.ManagerEmpId;
                        existing.MdfId = currentUserEmpSysId > 0 ? currentUserEmpSysId : currentUserId;
                        existing.MdfDateTime = DateTime.Now;

                        if (wfStatus == "Approved" || wfStatus == "Rejected")
                        {
                            existing.AprvdId = approverEmpSysId ?? existing.AprvdId;
                            existing.AprvdDateTime = row.ApprovalTime ?? DateTime.Now;
                            existing.AprvdRmks = aprvdRmks;
                            existing.ManagerAction = wfStatus;
                            existing.ManagerActionDateTime = row.ApprovalTime ?? DateTime.Now;
                            existing.HrAction = wfStatus;
                            existing.HrActionDateTime = row.ApprovalTime ?? DateTime.Now;
                        }

                        if (!oldIsApproved && newIsApproved)
                        {
                            approvedToSyncShift.Add(existing);
                        }
                        if (wfStatus == "Pending")
                        {
                            result.PendingCount++;
                        }

                        rowResult.ActionStatus = "Updated";
                        rowResult.Details = $"Updated existing {existing.ReqNo ?? "#" + existing.AtnExpId} ({oldWf} → {wfStatus}).";
                        result.UpdatedCount++;
                        result.Rows.Add(rowResult);
                        continue;
                    }

                    // Generate next sequential ReqNo (REG-YYYYMM-####)
                    string prefix = $"REG-{attDate:yyyyMM}-";
                    int nextSeq = nextSeqByPrefix.TryGetValue(prefix, out int curSeq) ? curSeq + 1 : 1;
                    nextSeqByPrefix[prefix] = nextSeq;
                    string reqNo = $"{prefix}{nextSeq:D4}";

                    var newExp = new HrEmpAttendExp
                    {
                        EmpSysId = empInfo.EmpSysId,
                        StDate = attDate,
                        EndDate = attDate,
                        ReqNo = reqNo,
                        ReqInTime = row.NewCheckIn,
                        ReqOutTime = row.NewCheckOut,
                        ActualInTime = row.OldCheckIn,
                        ActualOutTime = row.OldCheckOut,
                        TotalHours = totalHours,
                        ReasonCategory = reasonCat,
                        ReasonDescription = reasonDesc,
                        Note = note,
                        PeriodType = "SingleDay",
                        RqstId = empInfo.EmpSysId,
                        WfStatus = wfStatus,
                        WfStep = wfStep,
                        AprvdStatId = aprvdStatId,
                        RecStat = recStat,
                        ManagerEmpId = managerEmpSysId,
                        AprvdId = (wfStatus == "Approved" || wfStatus == "Rejected") ? approverEmpSysId : null,
                        AprvdDateTime = (wfStatus == "Approved" || wfStatus == "Rejected") ? (row.ApprovalTime ?? DateTime.Now) : null,
                        AprvdRmks = aprvdRmks,
                        ManagerAction = (wfStatus == "Approved" || wfStatus == "Rejected") ? wfStatus : null,
                        ManagerActionDateTime = (wfStatus == "Approved" || wfStatus == "Rejected") ? (row.ApprovalTime ?? DateTime.Now) : null,
                        HrAction = (wfStatus == "Approved" || wfStatus == "Rejected") ? wfStatus : null,
                        HrActionDateTime = (wfStatus == "Approved" || wfStatus == "Rejected") ? (row.ApprovalTime ?? DateTime.Now) : null,
                        IsLopApplied = false,
                        CrtId = currentUserId > 0 ? currentUserId : 1,
                        CrtDateTime = crtDt
                    };

                    _hrmContext.HrEmpAttendExp.Add(newExp);
                    existingExps.Add(newExp); // prevent duplicate rows within the same Excel upload

                    if (wfStatus == "Approved")
                    {
                        approvedToSyncShift.Add(newExp);
                    }
                    else if (wfStatus == "Pending")
                    {
                        result.PendingCount++;
                    }

                    rowResult.ReqNo = reqNo;
                    rowResult.ActionStatus = "Imported";
                    rowResult.Details = wfStatus == "Pending"
                        ? $"Imported as {reqNo} (Pending — ready for Approval Queue)."
                        : $"Imported as {reqNo} ({wfStatus}).";

                    result.ImportedCount++;
                    result.Rows.Add(rowResult);
                    pendingRowIdLinks.Add((rowResult, newExp));
                }

                // 4. Commit all HR_EmpAttendExp inserts and updates
                await _hrmContext.SaveChangesAsync();

                foreach (var (rowRes, entity) in pendingRowIdLinks)
                {
                    rowRes.AtnExpId = entity.AtnExpId;
                }

                // 5. Synchronize HR_EmpAtndcSft for newly Approved regularizations
                if (approvedToSyncShift.Count > 0)
                {
                    var empIdsToSync = approvedToSyncShift.Select(x => x.EmpSysId).Distinct().ToList();
                    var datesToSync = approvedToSyncShift.Select(x => x.StDate.Date).Distinct().ToList();

                    var existingShifts = await _hrmContext.HrEmpAtndcSft
                        .Where(s => empIdsToSync.Contains(s.EmpSysId) && datesToSync.Contains(s.AtndcDate) && s.RecStat == 1)
                        .ToListAsync();

                    foreach (var exp in approvedToSyncShift)
                    {
                        int wrkMnt = 0;
                        if (exp.ReqInTime.HasValue && exp.ReqOutTime.HasValue)
                        {
                            int diff = (int)(exp.ReqOutTime.Value - exp.ReqInTime.Value).TotalMinutes;
                            if (diff < 0) diff += 1440;
                            wrkMnt = diff;
                        }
                        else if (exp.TotalHours.HasValue && exp.TotalHours.Value > 0)
                        {
                            wrkMnt = (int)Math.Round(exp.TotalHours.Value * 60m);
                        }

                        var sft = existingShifts.FirstOrDefault(s => s.EmpSysId == exp.EmpSysId && s.AtndcDate.Date == exp.StDate.Date);
                        if (sft != null)
                        {
                            sft.InTime = exp.ReqInTime ?? sft.InTime;
                            sft.OutTime = exp.ReqOutTime ?? sft.OutTime;
                            sft.InSource = "REGULARIZED";
                            sft.OutSource = "REGULARIZED";
                            if (wrkMnt > 0) sft.WrkMnt = wrkMnt;
                            sft.AtndcStatId = 1;
                            sft.SlryDctFct = 0.00m;
                            sft.LateInMnt = 0;
                            sft.ErlyLvMnt = 0;
                            sft.MnlMdfd = true;
                            sft.Note = Truncate($"Regularized ({exp.ReqNo}): {exp.ReasonCategory}", 250);
                        }
                        else
                        {
                            var newSft = new HrEmpAtndcSft
                            {
                                EmpSysId = exp.EmpSysId,
                                AtndcDate = exp.StDate.Date,
                                SftId = 1,
                                InTime = exp.ReqInTime,
                                OutTime = exp.ReqOutTime,
                                InSource = "REGULARIZED",
                                OutSource = "REGULARIZED",
                                WrkMnt = wrkMnt,
                                AtndcStatId = 1,
                                SlryDctFct = 0.00m,
                                LateInMnt = 0,
                                ErlyLvMnt = 0,
                                MnlMdfd = true,
                                Note = Truncate($"Regularized ({exp.ReqNo}): {exp.ReasonCategory}", 250),
                                RecStat = 1,
                                CrtId = currentUserEmpSysId > 0 ? currentUserEmpSysId : 1,
                                CrtDateTime = DateTime.Now
                            };
                            _hrmContext.HrEmpAtndcSft.Add(newSft);
                            existingShifts.Add(newSft);
                        }

                        result.ShiftsSyncedCount++;
                    }

                    await _hrmContext.SaveChangesAsync();
                }

                result.Success = true;
                _logger.LogInformation(
                    "[HrEmpAtndcRegImport] Completed '{File}': Total={Total}, Imported={Imp}, Updated={Upd}, Skipped={Skip}, Failed={Fail}, Pending={Pend}, ShiftsSynced={Sft}",
                    result.FileName, result.TotalRows, result.ImportedCount, result.UpdatedCount, result.SkippedCount, result.FailedCount, result.PendingCount, result.ShiftsSyncedCount);

                return Json(result);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "[HrEmpAtndcRegImport] Error importing Excel file '{File}'", excelFile.FileName);
                result.Success = false;
                result.ErrorMessage = $"Import failed: {ex.Message}";
                return Json(result);
            }
        }

        private static bool HasAnyHeader(Dictionary<string, int> headers, params string[] names)
        {
            return names.Any(n => headers.ContainsKey(n));
        }

        private static int GetHeaderCol(Dictionary<string, int> headers, params string[] names)
        {
            foreach (var n in names)
            {
                if (headers.TryGetValue(n, out int col)) return col;
            }
            return -1;
        }

        private static string GetCellString(IWorksheet sheet, int row, Dictionary<string, int> headers, params string[] names)
        {
            int col = GetHeaderCol(headers, names);
            if (col < 1) return "";
            var cell = sheet[row, col];
            string val = cell.DisplayText;
            if (string.IsNullOrWhiteSpace(val)) val = cell.Value;
            return (val ?? "").Trim();
        }

        private static DateTime? GetCellDate(IWorksheet sheet, int row, Dictionary<string, int> headers, params string[] names)
        {
            return GetCellDateTime(sheet, row, headers, names)?.Date;
        }

        private static DateTime? GetCellDateTime(IWorksheet sheet, int row, Dictionary<string, int> headers, params string[] names)
        {
            int col = GetHeaderCol(headers, names);
            if (col < 1) return null;

            var cell = sheet[row, col];
            if (cell.HasDateTime)
            {
                try { return cell.DateTime; } catch { }
            }

            if (cell.HasNumber && cell.Number > 20000 && cell.Number < 80000)
            {
                try { return DateTime.FromOADate(cell.Number); } catch { }
            }

            string raw = (cell.DisplayText ?? cell.Value ?? "").Trim();
            if (string.IsNullOrWhiteSpace(raw) || raw == "-") return null;

            if (double.TryParse(raw, NumberStyles.Any, CultureInfo.InvariantCulture, out double oa) && oa > 20000 && oa < 80000)
            {
                try { return DateTime.FromOADate(oa); } catch { }
            }

            string[] formats =
            {
                "dd-MMM-yyyy", "dd-MMM-yyyy hh:mm tt", "dd-MMM-yyyy HH:mm:ss", "dd-MMM-yyyy HH:mm",
                "d-MMM-yyyy", "d-MMM-yyyy hh:mm tt",
                "dd/MM/yyyy", "dd/MM/yyyy HH:mm", "dd/MM/yyyy hh:mm tt",
                "dd-MM-yyyy", "yyyy-MM-dd", "yyyy-MM-dd HH:mm:ss",
                "MM/dd/yyyy", "M/d/yyyy", "dd MMM yyyy"
            };
            if (DateTime.TryParseExact(raw, formats, CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime parsedExact))
                return parsedExact;

            if (DateTime.TryParse(raw, CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime parsed))
                return parsed;

            return null;
        }

        private static TimeSpan? GetCellTime(IWorksheet sheet, int row, Dictionary<string, int> headers, params string[] names)
        {
            int col = GetHeaderCol(headers, names);
            if (col < 1) return null;

            var cell = sheet[row, col];
            if (cell.HasDateTime)
            {
                try { return cell.DateTime.TimeOfDay; } catch { }
            }

            if (cell.HasNumber && cell.Number >= 0 && cell.Number < 1)
            {
                try { return TimeSpan.FromDays(cell.Number); } catch { }
            }

            string raw = (cell.DisplayText ?? cell.Value ?? "").Trim();
            if (string.IsNullOrWhiteSpace(raw) || raw == "-") return null;

            string[] formats = { "hh:mm tt", "h:mm tt", "hh:mm:ss tt", "h:mm:ss tt", "HH:mm", "H:mm", "HH:mm:ss", "H:mm:ss" };
            if (DateTime.TryParseExact(raw, formats, CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime dtExact))
                return dtExact.TimeOfDay;

            if (TimeSpan.TryParse(raw, CultureInfo.InvariantCulture, out TimeSpan ts))
                return ts;

            if (DateTime.TryParse(raw, CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime dt))
                return dt.TimeOfDay;

            return null;
        }

        private static decimal? ParseHours(string hoursRaw, TimeSpan? inTime, TimeSpan? outTime)
        {
            if (!string.IsNullOrWhiteSpace(hoursRaw) && hoursRaw.Trim() != "-")
            {
                string s = hoursRaw.Trim();
                // Format HH:mm (e.g. 08:15 -> 8.25)
                var m = Regex.Match(s, @"^(\d{1,2}):(\d{2})(?::\d{2})?$");
                if (m.Success && int.TryParse(m.Groups[1].Value, out int hh) && int.TryParse(m.Groups[2].Value, out int mm))
                {
                    return Math.Round(hh + (mm / 60.0m), 2);
                }

                if (decimal.TryParse(s, NumberStyles.Any, CultureInfo.InvariantCulture, out decimal dec) && dec >= 0)
                {
                    return Math.Round(dec, 2);
                }
            }

            if (inTime.HasValue && outTime.HasValue)
            {
                double mins = (outTime.Value - inTime.Value).TotalMinutes;
                if (mins < 0) mins += 1440;
                return Math.Round((decimal)(mins / 60.0), 2);
            }

            return null;
        }

        private static string ExtractEmpId(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return "";
            string trimmed = raw.Trim();
            if (Regex.IsMatch(trimmed, @"^\d{2,10}$")) return trimmed;
            var m = Regex.Match(trimmed, @"(\d{2,10})");
            return m.Success ? m.Groups[1].Value : trimmed;
        }

        private static int? ResolveApproverEmpSysId(string approverRaw, Dictionary<string, (int EmpSysId, string FullName)> empByCode)
        {
            if (string.IsNullOrWhiteSpace(approverRaw)) return null;
            var m = Regex.Match(approverRaw.Trim(), @"^(\d{2,10})\b");
            if (m.Success && empByCode.TryGetValue(m.Groups[1].Value, out var info))
            {
                return info.EmpSysId;
            }
            return null;
        }

        private static (string WfStatus, int AprvdStatId, short RecStat, int WfStep) MapApprovalStatus(string rawStat)
        {
            if (string.IsNullOrWhiteSpace(rawStat))
                return ("Pending", 0, 1, 1);

            string s = rawStat.Trim();
            if (s.Equals("Approved", StringComparison.OrdinalIgnoreCase) ||
                s.Equals("System Approved", StringComparison.OrdinalIgnoreCase))
                return ("Approved", 1, 1, 3);

            if (s.Equals("Rejected", StringComparison.OrdinalIgnoreCase))
                return ("Rejected", 2, 0, 3);

            if (s.Equals("Cancelled", StringComparison.OrdinalIgnoreCase) ||
                s.Equals("Canceled", StringComparison.OrdinalIgnoreCase))
                return ("Cancelled", 3, 0, 3);

            // Waiting for approval, Pending, PendingManager, PendingHR, etc.
            return ("Pending", 0, 1, 1);
        }

        private static string NormalizeExistingStatus(string wfStatus, int? aprvdStatId)
        {
            string norm = (wfStatus ?? "").Trim();
            if (norm.Equals("Approved", StringComparison.OrdinalIgnoreCase) || aprvdStatId == 1)
                return "Approved";
            if (norm.Equals("Rejected", StringComparison.OrdinalIgnoreCase) || aprvdStatId == 2)
                return "Rejected";
            if (norm.Equals("Cancelled", StringComparison.OrdinalIgnoreCase) || aprvdStatId == 3)
                return "Cancelled";
            return "Pending";
        }

        private static string FormatTime(TimeSpan ts)
        {
            return DateTime.Today.Add(ts).ToString("hh:mm tt", CultureInfo.InvariantCulture);
        }

        private static string Truncate(string val, int maxLen)
        {
            if (string.IsNullOrEmpty(val)) return val;
            return val.Length <= maxLen ? val : val.Substring(0, maxLen);
        }

        private class ParsedRegRow
        {
            public int RowNumber { get; set; }
            public string EmpIdRaw { get; set; }
            public string EmpNameRaw { get; set; }
            public DateTime? AttendanceDate { get; set; }
            public TimeSpan? OldCheckIn { get; set; }
            public TimeSpan? NewCheckIn { get; set; }
            public TimeSpan? OldCheckOut { get; set; }
            public TimeSpan? NewCheckOut { get; set; }
            public string NewHoursRaw { get; set; }
            public string ReasonRaw { get; set; }
            public string DescriptionRaw { get; set; }
            public string StatusRaw { get; set; }
            public string ApproverRaw { get; set; }
            public DateTime? ApprovalTime { get; set; }
            public DateTime? CreatedTime { get; set; }
        }
    }
}
