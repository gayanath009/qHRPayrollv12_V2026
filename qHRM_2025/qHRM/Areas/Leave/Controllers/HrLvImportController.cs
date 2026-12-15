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
using qHRM.Areas.Leave.Data;
using qHRM.Areas.Leave.Models;
using qHRM.Models;
using Syncfusion.XlsIO;

namespace qHRM.Areas.Leave.Controllers
{
    [Area("Leave")]
    [Authorize]
    public class HrLvImportController : Controller
    {
        private readonly qHRMasterContext _hrmContext;
        private readonly LeaveBalanceService _balanceService;
        private readonly ILogger<HrLvImportController> _logger;

        // Explicit Zoho -> qHRM HR_LvType.LvTyp_Id mappings
        private static readonly Dictionary<string, int> ZohoLeaveTypeMap = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
        {
            { "Annual Leave - Based Joining Month", 1 },
            { "Annual Leave", 1 },
            { "Annual", 1 },
            { "Sick Leave", 3 },
            { "Sick", 3 },
            { "Casual Leave", 4 },
            { "Casual", 4 },
            { "Emergency-Paid", 7 },
            { "Emergency Leave - Paid", 7 },
            { "Maternity Leave", 12 },
            { "Maternity", 12 },
            { "HAJJI Leave", 13 },
            { "Hajj Leave", 13 },
            { "HAJJI", 13 },
            { "Emergency Leave", 14 },
            { "Emergency-Unpaid", 14 },
            { "Emergency Leave - Unpaid", 14 }
        };

        public HrLvImportController(
            qHRMasterContext hrmContext,
            LeaveBalanceService balanceService,
            ILogger<HrLvImportController> logger)
        {
            _hrmContext = hrmContext;
            _balanceService = balanceService;
            _logger = logger;
        }

        private bool HasPrivilege()
        {
            return HttpContext.Session.GetString("LV_IMPORT") != null;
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
                return Unauthorized(new { success = false, errorMessage = "You do not have permission to import leave records." });

            var result = new LeaveImportResultViewModel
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
            int currentUserEmpSysId = HttpContext.Session.GetInt32("userEmpSysId") ?? 0;

            try
            {
                // 1. Parse Excel rows using Syncfusion.XlsIO
                var parsedRows = new List<ParsedExcelRow>();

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

                        // Map headers (Row 1)
                        var headers = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                        for (int c = 1; c <= lastCol; c++)
                        {
                            string h = (sheet[1, c].DisplayText ?? sheet[1, c].Value ?? "").Trim();
                            if (!string.IsNullOrEmpty(h) && !headers.ContainsKey(h))
                            {
                                headers[h] = c;
                            }
                        }

                        // Verify required columns exist
                        if (!HasAnyHeader(headers, "Employee ID", "Emp ID", "EmpId") ||
                            !HasAnyHeader(headers, "Leave type", "Leave Type") ||
                            !HasAnyHeader(headers, "From", "Start Date", "From Date") ||
                            !HasAnyHeader(headers, "To", "End Date", "To Date"))
                        {
                            result.Success = false;
                            result.ErrorMessage = "Excel format mismatch. Expected columns: Employee ID, Leave type, From, To (please import the Leave File exported from Zoho Leave Tracker).";
                            return Json(result);
                        }

                        for (int r = 2; r <= lastRow; r++)
                        {
                            string zohoId = GetCellString(sheet, r, headers, "ZOHO_LINK_ID", "Zoho ID", "ZohoId");
                            string empRaw = GetCellString(sheet, r, headers, "Employee ID", "Emp ID", "EmpId");
                            string addedBy = GetCellString(sheet, r, headers, "Added By");
                            string leaveTypeRaw = GetCellString(sheet, r, headers, "Leave type", "Leave Type");
                            string daysRaw = GetCellString(sheet, r, headers, "Days/Hours Taken", "Days", "No. of Days");
                            string statusRaw = GetCellString(sheet, r, headers, "Approval Status", "Status");
                            string reasonRaw = GetCellString(sheet, r, headers, "Reason for leave", "Reason", "Note");
                            DateTime? fromDt = GetCellDate(sheet, r, headers, "From", "Start Date", "From Date");
                            DateTime? toDt = GetCellDate(sheet, r, headers, "To", "End Date", "To Date");
                            DateTime? addedDt = GetCellDateTime(sheet, r, headers, "Added Time", "Created Date");

                            // Skip completely blank trailing rows
                            if (string.IsNullOrWhiteSpace(zohoId) &&
                                string.IsNullOrWhiteSpace(empRaw) &&
                                string.IsNullOrWhiteSpace(leaveTypeRaw) &&
                                !fromDt.HasValue &&
                                !toDt.HasValue)
                            {
                                continue;
                            }

                            parsedRows.Add(new ParsedExcelRow
                            {
                                RowNumber = r,
                                ZohoId = zohoId,
                                EmpRaw = empRaw,
                                AddedBy = addedBy,
                                LeaveTypeRaw = leaveTypeRaw,
                                FromDate = fromDt,
                                ToDate = toDt,
                                DaysRaw = daysRaw,
                                StatusRaw = statusRaw,
                                ReasonRaw = reasonRaw,
                                AddedTime = addedDt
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

                var dbLeaveTypes = await _hrmContext.HrLvType
                    .AsNoTracking()
                    .Select(lt => new { lt.LvTypId, NameEng = (lt.NameEng ?? "").Trim() })
                    .ToListAsync();

                var lvTypeIdByName = new Dictionary<string, int>(ZohoLeaveTypeMap, StringComparer.OrdinalIgnoreCase);
                var lvTypeNameById = new Dictionary<int, string>();
                foreach (var lt in dbLeaveTypes)
                {
                    lvTypeNameById[lt.LvTypId] = lt.NameEng;
                    if (!string.IsNullOrEmpty(lt.NameEng) && !lvTypeIdByName.ContainsKey(lt.NameEng))
                    {
                        lvTypeIdByName[lt.NameEng] = lt.LvTypId;
                    }
                }

                // Load existing leave records for fast deduplication
                var existingLeaves = await _hrmContext.HrLvRegister.ToListAsync();

                // Build next Incident map per EmpSysId (to satisfy unique index IX_HR_LvRegister_UQ0 on (Emp_Sys_Id, Incident))
                var nextIncidentByEmp = existingLeaves
                    .Where(l => l.EmpSysId.HasValue)
                    .GroupBy(l => l.EmpSysId.Value)
                    .ToDictionary(g => g.Key, g => g.Max(x => x.Incident));

                // Track affected (EmpSysId, LvTypId, LvYear) & newly approved LvIds for balance synchronization
                var affectedBalanceKeys = new HashSet<(int EmpSysId, int LvTypId, int LvYear)>();
                var newlyApprovedRecords = new List<HrLvRegister>();
                var restoredLeaveIds = new List<(int LvId, string Reason)>();

                // 3. Process each Excel row
                foreach (var row in parsedRows)
                {
                    var rowResult = new LeaveImportRowResult
                    {
                        RowNumber = row.RowNumber,
                        ZohoId = row.ZohoId,
                        LeaveType = row.LeaveTypeRaw,
                        FromDate = row.FromDate.HasValue ? row.FromDate.Value.ToString("yyyy-MM-dd") : "",
                        ToDate = row.ToDate.HasValue ? row.ToDate.Value.ToString("yyyy-MM-dd") : "",
                        ExcelStatus = string.IsNullOrWhiteSpace(row.StatusRaw) ? "Approved" : row.StatusRaw
                    };

                    // Extract Employee ID
                    string empId = ExtractEmpId(row.EmpRaw, row.AddedBy);
                    rowResult.EmpId = empId;

                    if (string.IsNullOrWhiteSpace(empId))
                    {
                        rowResult.ActionStatus = "Failed";
                        rowResult.Details = $"Could not extract Employee ID from '{row.EmpRaw}'.";
                        result.FailedCount++;
                        result.Rows.Add(rowResult);
                        continue;
                    }

                    if (!empByCode.TryGetValue(empId, out var empInfo))
                    {
                        rowResult.ActionStatus = "Failed";
                        rowResult.Details = $"Employee ID '{empId}' was not found in qHRM.";
                        result.FailedCount++;
                        result.Rows.Add(rowResult);
                        continue;
                    }
                    rowResult.EmployeeName = empInfo.FullName;

                    // Skip Absent rows explicitly (matching Zoho export behavior)
                    if (string.Equals(row.LeaveTypeRaw?.Trim(), "Absent", StringComparison.OrdinalIgnoreCase))
                    {
                        rowResult.ActionStatus = "Skipped";
                        rowResult.Details = "Leave type is 'Absent' — excluded from Leave Register.";
                        result.SkippedCount++;
                        result.Rows.Add(rowResult);
                        continue;
                    }

                    // Resolve Leave Type
                    if (string.IsNullOrWhiteSpace(row.LeaveTypeRaw) || !lvTypeIdByName.TryGetValue(row.LeaveTypeRaw.Trim(), out int lvTypId))
                    {
                        rowResult.ActionStatus = "Failed";
                        rowResult.Details = $"Unrecognized Leave Type '{row.LeaveTypeRaw}'.";
                        result.FailedCount++;
                        result.Rows.Add(rowResult);
                        continue;
                    }
                    rowResult.LeaveType = lvTypeNameById.TryGetValue(lvTypId, out var canonicalLtName) ? canonicalLtName : row.LeaveTypeRaw;

                    // Validate dates
                    if (!row.FromDate.HasValue || !row.ToDate.HasValue)
                    {
                        rowResult.ActionStatus = "Failed";
                        rowResult.Details = "Missing or invalid From / To date.";
                        result.FailedCount++;
                        result.Rows.Add(rowResult);
                        continue;
                    }

                    DateTime stDate = row.FromDate.Value.Date;
                    DateTime endDate = row.ToDate.Value.Date;
                    if (endDate < stDate)
                    {
                        rowResult.ActionStatus = "Failed";
                        rowResult.Details = $"End Date ({endDate:yyyy-MM-dd}) is earlier than Start Date ({stDate:yyyy-MM-dd}).";
                        result.FailedCount++;
                        result.Rows.Add(rowResult);
                        continue;
                    }

                    // Parse days
                    int daysInt = ParseDays(row.DaysRaw, stDate, endDate);
                    rowResult.Days = daysInt;

                    // Map approval status
                    string wfStat = MapApprovalStatus(row.StatusRaw);
                    short recStat = (wfStat == "Approved" || wfStat == "Pending") ? (short)1 : (short)0;
                    int lvYear = stDate.Year;
                    DateTime crtDt = row.AddedTime ?? DateTime.Now;

                    // Build Note with [ZohoId:...] tag when ZohoId is provided
                    string note = BuildNote(row.ReasonRaw, row.ZohoId);

                    // Check for existing duplicate record:
                    // 1) By [ZohoId:<id>] tag in Note
                    // 2) By (EmpSysId, LvTypId, StDate, EndDate)
                    HrLvRegister existing = null;
                    if (!string.IsNullOrWhiteSpace(row.ZohoId))
                    {
                        string zohoTag = $"[ZohoId:{row.ZohoId}]";
                        existing = existingLeaves.FirstOrDefault(x =>
                            !string.IsNullOrEmpty(x.Note) &&
                            x.Note.IndexOf(zohoTag, StringComparison.OrdinalIgnoreCase) >= 0);
                    }

                    if (existing == null)
                    {
                        existing = existingLeaves
                            .Where(x => x.EmpSysId == empInfo.EmpSysId &&
                                        x.LvTypId == lvTypId &&
                                        x.StDate.Date == stDate &&
                                        x.EndDate.Date == endDate)
                            .OrderByDescending(x => x.RecStat)
                            .ThenByDescending(x => x.LvId)
                            .FirstOrDefault();
                    }

                    if (existing != null)
                    {
                        rowResult.LvId = existing.LvId;
                        string oldWfStat = existing.WfStat ?? "";
                        bool oldIsApproved = string.Equals(oldWfStat, "Approved", StringComparison.OrdinalIgnoreCase) || existing.RecStat == 2;
                        bool newIsApproved = string.Equals(wfStat, "Approved", StringComparison.OrdinalIgnoreCase);

                        // Exact match or overwrite disabled -> Skip cleanly
                        bool isSame = string.Equals(oldWfStat, wfStat, StringComparison.OrdinalIgnoreCase)
                                      && existing.RecStat == recStat
                                      && existing.Days == daysInt;

                        if (isSame || !overwriteExisting)
                        {
                            rowResult.ActionStatus = "Skipped";
                            rowResult.Details = $"Already exists in qHRM (Leave #{existing.LvId}, Status: {existing.WfStatDisplay}) — skipped without duplicating.";
                            result.SkippedCount++;
                            result.Rows.Add(rowResult);
                            continue;
                        }

                        // Never downgrade an already-Approved qHRM record back to Pending
                        if (oldIsApproved && string.Equals(wfStat, "Pending", StringComparison.OrdinalIgnoreCase))
                        {
                            rowResult.ActionStatus = "Skipped";
                            rowResult.Details = $"Already Approved in qHRM (Leave #{existing.LvId}) — skipped (will not downgrade to Pending).";
                            result.SkippedCount++;
                            result.Rows.Add(rowResult);
                            continue;
                        }

                        // Update existing record
                        existing.WfStat = wfStat;
                        existing.RecStat = recStat;
                        existing.Days = daysInt;
                        existing.LvYear = lvYear;
                        if (!string.IsNullOrWhiteSpace(note))
                        {
                            existing.Note = note;
                        }

                        affectedBalanceKeys.Add((empInfo.EmpSysId, lvTypId, lvYear));

                        if (!oldIsApproved && newIsApproved)
                        {
                            newlyApprovedRecords.Add(existing);
                        }
                        else if (oldIsApproved && !newIsApproved)
                        {
                            restoredLeaveIds.Add((existing.LvId, $"Leave Excel Import ({wfStat})"));
                        }

                        rowResult.ActionStatus = "Updated";
                        rowResult.Details = $"Updated existing Leave #{existing.LvId} ({(string.IsNullOrEmpty(oldWfStat) ? "Legacy" : oldWfStat)} → {wfStat}, {daysInt} day(s)).";
                        result.UpdatedCount++;
                        result.Rows.Add(rowResult);
                        continue;
                    }

                    // Insert new leave record
                    int nextInc = nextIncidentByEmp.TryGetValue(empInfo.EmpSysId, out int curInc) ? curInc + 1 : 1;
                    nextIncidentByEmp[empInfo.EmpSysId] = nextInc;

                    var newLeave = new HrLvRegister
                    {
                        EmpSysId = empInfo.EmpSysId,
                        LvTypId = lvTypId,
                        LvYear = lvYear,
                        Incident = nextInc,
                        StDate = stDate,
                        EndDate = endDate,
                        Days = daysInt,
                        CurrAvblDays = 0,
                        LvSdlId = null,
                        DocId = null,
                        RjnDate = null,
                        RjnStat = -1,
                        Note = note,
                        RecStat = recStat,
                        CrtId = currentUserId > 0 ? currentUserId : 1,
                        CrtDateTime = crtDt,
                        WfStat = wfStat,
                        WfInstId = null
                    };

                    _hrmContext.HrLvRegister.Add(newLeave);
                    existingLeaves.Add(newLeave); // prevent duplicate rows within the same Excel upload

                    if (wfStat == "Approved" || wfStat == "Pending")
                    {
                        affectedBalanceKeys.Add((empInfo.EmpSysId, lvTypId, lvYear));
                    }
                    if (wfStat == "Approved")
                    {
                        newlyApprovedRecords.Add(newLeave);
                    }

                    rowResult.ActionStatus = "Imported";
                    rowResult.Details = $"Imported ({wfStat}, {daysInt} day(s)).";
                    // Temporarily tag rowResult with reference to fill LvId after SaveChanges
                    rowResult.LvId = null;
                    result.ImportedCount++;
                    result.Rows.Add(rowResult);
                    _pendingRowIdLinks.Add((rowResult, newLeave));
                }

                // 4. Commit all HR_LvRegister inserts and updates
                await _hrmContext.SaveChangesAsync();

                // Populate generated LvId on row results
                foreach (var (rowRes, entity) in _pendingRowIdLinks)
                {
                    rowRes.LvId = entity.LvId;
                    rowRes.Details = $"Imported as Leave #{entity.LvId} ({entity.WfStat}, {entity.Days} day(s)).";
                }

                // 5. Update Leave Balances & Audit Ledger for affected employees
                if (restoredLeaveIds.Count > 0 || newlyApprovedRecords.Count > 0 || affectedBalanceKeys.Count > 0)
                {
                    // 5a. Restore balances for leaves changed from Approved -> Cancelled/Rejected
                    foreach (var (lvId, reason) in restoredLeaveIds)
                    {
                        bool ok = await _balanceService.RestoreLeaveBalanceAsync(lvId, reason, currentUserEmpSysId);
                        if (ok) result.LedgerTxnsAddedCount++;
                    }

                    // 5b. Load Opening Balance snapshots so we don't double-deduct pre-snapshot historical records
                    var affectedEmpIds = affectedBalanceKeys.Select(k => k.EmpSysId).Distinct().ToList();
                    var openingSnapshots = await _hrmContext.HrLvOpeningBalance
                        .AsNoTracking()
                        .Where(o => affectedEmpIds.Contains(o.EmpSysId))
                        .ToListAsync();

                    // Log deduction transactions for newly approved post-snapshot leaves
                    foreach (var lv in newlyApprovedRecords)
                    {
                        if (!lv.EmpSysId.HasValue || !lv.LvTypId.HasValue) continue;

                        var snap = openingSnapshots.FirstOrDefault(o =>
                            o.EmpSysId == lv.EmpSysId.Value &&
                            o.LvTypId == lv.LvTypId.Value &&
                            o.LvYear == lv.LvYear);

                        bool isPostSnapshot = snap == null || !snap.SnapshotDate.HasValue || lv.CrtDateTime > snap.SnapshotDate.Value;
                        if (isPostSnapshot)
                        {
                            bool alreadyLogged = await _hrmContext.HrLvBalanceTransaction
                                .AnyAsync(t => t.LvId == lv.LvId && t.TrnType == "Leave Approved");

                            if (!alreadyLogged)
                            {
                                bool deducted = await _balanceService.DeductLeaveBalanceAsync(lv.LvId, currentUserEmpSysId);
                                if (deducted) result.LedgerTxnsAddedCount++;
                            }
                        }
                    }

                    // 5c. Sync HR_LvRunningBalance for every affected (EmpSysId, LvYear) using LeaveBalanceService
                    var empYearPairs = affectedBalanceKeys
                        .Select(k => (k.EmpSysId, k.LvYear))
                        .Distinct()
                        .ToList();

                    foreach (var (empSysId, lvYear) in empYearPairs)
                    {
                        var computedBalances = await _balanceService.GetEmployeeLeaveBalancesAsync(empSysId, lvYear);
                        var affectedTypesForEmpYear = affectedBalanceKeys
                            .Where(k => k.EmpSysId == empSysId && k.LvYear == lvYear)
                            .Select(k => k.LvTypId)
                            .ToHashSet();

                        foreach (var bal in computedBalances.Where(b => affectedTypesForEmpYear.Contains(b.LvTypId)))
                        {
                            var runBal = await _hrmContext.HrLvRunningBalance
                                .FirstOrDefaultAsync(r => r.EmpSysId == empSysId && r.LvTypId == bal.LvTypId && r.LvYear == lvYear);

                            decimal remaining = Math.Max(0m, bal.Entitlement - bal.Used);

                            if (runBal == null)
                            {
                                _hrmContext.HrLvRunningBalance.Add(new HrLvRunningBalance
                                {
                                    EmpSysId = empSysId,
                                    LvTypId = bal.LvTypId,
                                    LvYear = lvYear,
                                    EntitledDays = bal.Entitlement,
                                    UsedDays = bal.Used,
                                    BalanceDays = remaining,
                                    LastUpdated = DateTime.Now
                                });
                                result.BalancesUpdatedCount++;
                            }
                            else
                            {
                                runBal.EntitledDays = bal.Entitlement;
                                runBal.UsedDays = bal.Used;
                                runBal.BalanceDays = remaining;
                                runBal.LastUpdated = DateTime.Now;
                                result.BalancesUpdatedCount++;
                            }
                        }
                    }

                    await _hrmContext.SaveChangesAsync();
                }

                result.Success = true;
                _logger.LogInformation(
                    "[HrLvImport] Completed '{File}': Total={Total}, Imported={Imp}, Updated={Upd}, Skipped={Skip}, Failed={Fail}, BalancesSynced={Bal}",
                    result.FileName, result.TotalRows, result.ImportedCount, result.UpdatedCount, result.SkippedCount, result.FailedCount, result.BalancesUpdatedCount);

                return Json(result);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "[HrLvImport] Error importing Excel file '{File}'", excelFile.FileName);
                result.Success = false;
                result.ErrorMessage = $"Import failed: {ex.Message}";
                return Json(result);
            }
        }

        private readonly List<(LeaveImportRowResult RowResult, HrLvRegister Entity)> _pendingRowIdLinks
            = new List<(LeaveImportRowResult, HrLvRegister)>();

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
            var dt = GetCellDateTime(sheet, row, headers, names);
            return dt?.Date;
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
            if (string.IsNullOrWhiteSpace(raw)) return null;

            if (double.TryParse(raw, NumberStyles.Any, CultureInfo.InvariantCulture, out double oa) && oa > 20000 && oa < 80000)
            {
                try { return DateTime.FromOADate(oa); } catch { }
            }

            string[] formats =
            {
                "dd-MMM-yyyy", "dd-MMM-yyyy HH:mm:ss", "dd/MM/yyyy", "dd-MM-yyyy",
                "yyyy-MM-dd", "yyyy-MM-dd HH:mm:ss", "MM/dd/yyyy", "M/d/yyyy",
                "d-MMM-yyyy", "dd MMM yyyy"
            };
            if (DateTime.TryParseExact(raw, formats, CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime parsedExact))
                return parsedExact;

            if (DateTime.TryParse(raw, CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime parsed))
                return parsed;

            return null;
        }

        private static string ExtractEmpId(string empRaw, string addedBy)
        {
            if (!string.IsNullOrWhiteSpace(empRaw))
            {
                var m = Regex.Match(empRaw.Trim(), @"(\d{2,10})\s*$");
                if (m.Success) return m.Groups[1].Value;
            }
            if (!string.IsNullOrWhiteSpace(addedBy))
            {
                var m = Regex.Match(addedBy.Trim(), @"^(\d{2,10})\s*-");
                if (m.Success) return m.Groups[1].Value;
            }
            return (empRaw ?? "").Trim();
        }

        private static int ParseDays(string daysRaw, DateTime stDate, DateTime endDate)
        {
            if (!string.IsNullOrWhiteSpace(daysRaw))
            {
                var m = Regex.Match(daysRaw, @"([0-9]+(\.[0-9]+)?)");
                if (m.Success && double.TryParse(m.Groups[1].Value, NumberStyles.Any, CultureInfo.InvariantCulture, out double dVal) && dVal > 0)
                {
                    return (int)Math.Ceiling(dVal);
                }
            }
            return Math.Max(1, (endDate.Date - stDate.Date).Days + 1);
        }

        private static string MapApprovalStatus(string rawStat)
        {
            if (string.IsNullOrWhiteSpace(rawStat)) return "Approved";
            string s = rawStat.Trim();
            if (s.Equals("Approved", StringComparison.OrdinalIgnoreCase) ||
                s.Equals("System Approved", StringComparison.OrdinalIgnoreCase))
                return "Approved";
            if (s.Equals("Pending", StringComparison.OrdinalIgnoreCase))
                return "Pending";
            if (s.Equals("Rejected", StringComparison.OrdinalIgnoreCase))
                return "Rejected";
            if (s.Equals("Cancelled", StringComparison.OrdinalIgnoreCase) ||
                s.Equals("Canceled", StringComparison.OrdinalIgnoreCase))
                return "Cancelled";
            return "Pending";
        }

        private static string BuildNote(string reasonRaw, string zohoId)
        {
            string reason = (reasonRaw ?? "").Trim();
            string tag = string.IsNullOrWhiteSpace(zohoId) ? "" : $"[ZohoId:{zohoId.Trim()}]";

            string note;
            if (string.IsNullOrWhiteSpace(reason))
                note = string.IsNullOrWhiteSpace(tag) ? "Imported from Excel" : tag;
            else if (string.IsNullOrWhiteSpace(tag))
                note = reason;
            else
                note = $"{reason} {tag}";

            if (note.Length > 245)
            {
                if (!string.IsNullOrWhiteSpace(tag))
                {
                    int maxR = Math.Max(0, 245 - tag.Length - 1);
                    note = reason.Substring(0, Math.Min(reason.Length, maxR)) + " " + tag;
                }
                else
                {
                    note = note.Substring(0, 245);
                }
            }
            return note;
        }

        private class ParsedExcelRow
        {
            public int RowNumber { get; set; }
            public string ZohoId { get; set; }
            public string EmpRaw { get; set; }
            public string AddedBy { get; set; }
            public string LeaveTypeRaw { get; set; }
            public DateTime? FromDate { get; set; }
            public DateTime? ToDate { get; set; }
            public string DaysRaw { get; set; }
            public string StatusRaw { get; set; }
            public string ReasonRaw { get; set; }
            public DateTime? AddedTime { get; set; }
        }
    }
}
