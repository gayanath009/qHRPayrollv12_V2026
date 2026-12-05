using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using qHRM.Areas.HRLetters.Data;
using qHRM.Areas.HRLetters.Services;
using qHRM.Areas.HRLetters.ViewModels;
using qHRM.Extensions.Alerts;
using qHRM.Models;

namespace qHRM.Areas.HRLetters.Controllers
{
    [Area("HRLetters")]
    [Authorize]
    public class HRLetterController : Controller
    {
        private readonly HRLetterDbContext _db;
        private readonly qHRMasterContext _hrmContext;
        private readonly IHRRequestService _requestService;
        private readonly IHRWorkflowService _workflowService;
        private readonly IHRTemplateService _templateService;

        public HRLetterController(
            HRLetterDbContext db,
            qHRMasterContext hrmContext,
            IHRRequestService requestService,
            IHRWorkflowService workflowService,
            IHRTemplateService templateService)
        {
            _db = db;
            _hrmContext = hrmContext;
            _requestService = requestService;
            _workflowService = workflowService;
            _templateService = templateService;
        }

        private int CurrentEmpSysId => HttpContext.Session.GetInt32("userEmpSysId") ?? 0;
        private string CurrentUserFullName => HttpContext.Session.GetString("userFullName") ?? User.Identity?.Name ?? "User";
        private int CurrentGrpId => HttpContext.Session.GetInt32("userGrpId") ?? 0;
        private bool IsHrAdmin => CurrentGrpId == 1 || CurrentGrpId == 2 || CurrentGrpId == 3 || CurrentGrpId == 9;

        // GET: HRLetters/HRLetter/Index
        public async Task<IActionResult> Index(string scope = "mine")
        {
            if (CurrentEmpSysId <= 0)
                return RedirectToPage("/Account/Login", new { area = "Identity" });

            bool showAll = string.Equals(scope, "all", StringComparison.OrdinalIgnoreCase) && IsHrAdmin;
            var requests = showAll
                ? await _requestService.GetAllRequestsAsync()
                : await _requestService.GetRequestsForEmployeeAsync(CurrentEmpSysId);

            ViewBag.Scope = showAll ? "all" : "mine";
            ViewBag.IsHrAdmin = IsHrAdmin;
            ViewBag.PendingCount = await _workflowService.GetPendingCountForApproverAsync(CurrentEmpSysId);
            return View(requests);
        }

        // GET: HRLetters/HRLetter/Create
        public async Task<IActionResult> Create(string category = "Salary Certificate", int? empSysId = null)
        {
            if (CurrentEmpSysId <= 0)
                return RedirectToPage("/Account/Login", new { area = "Identity" });

            int targetEmpId = (empSysId.HasValue && empSysId.Value > 0 && IsHrAdmin) ? empSysId.Value : CurrentEmpSysId;
            var profile = await _requestService.GetEmployeeProfileAsync(targetEmpId);
            if (profile == null)
                return RedirectToAction(nameof(Index)).WithDanger("HR Letters", "Employee profile could not be loaded.");

            var vm = new HRLetterRequestViewModel
            {
                EmpSysId = profile.EmpSysId,
                EmpId = profile.EmpId,
                EmployeeName = profile.FullName,
                Department = profile.Department,
                ReportingManager = profile.ReportingManager,
                Designation = profile.Designation,
                DateOfJoin = profile.DateOfJoin.ToString("dd-MMM-yyyy"),
                WorkType = profile.WorkType,
                SeatingLocation = profile.SeatingLocation,
                QID = profile.QID,
                PassportNumber = profile.PassportNumber,
                Nationality = profile.Nationality,
                LetterCategory = category,
                SalaryCertSubType = "BankLoan",
                BankName = profile.BankName,
                AccountNumber = profile.AccountNumber,
                CurrentSalary = profile.MonthlyGrossSalary > 0 ? profile.MonthlyGrossSalary : (decimal?)null,
                SignatureFlow = "HR_SIGNATURE",
                IncludeSalary = true,
                CanSelectEmployee = IsHrAdmin
            };

            if (IsHrAdmin)
            {
                ViewBag.Employees = await _hrmContext.HrEmpGenInfo.AsNoTracking()
                    .Where(e => e.CurrStat == 1)
                    .OrderBy(e => e.FirstName)
                    .Select(e => new { e.EmpSysId, Name = e.EmpId + " - " + e.FirstName + " " + e.LastName })
                    .ToListAsync();
            }

            return View(vm);
        }

        // AJAX: HRLetters/HRLetter/GetEmployeeProfile?empSysId=123
        [HttpGet]
        public async Task<IActionResult> GetEmployeeProfile(int empSysId)
        {
            if (!IsHrAdmin && empSysId != CurrentEmpSysId)
                return Forbid();

            var profile = await _requestService.GetEmployeeProfileAsync(empSysId);
            if (profile == null) return NotFound();

            return Json(new
            {
                empSysId = profile.EmpSysId,
                empId = profile.EmpId,
                employeeName = profile.FullName,
                department = profile.Department,
                reportingManager = profile.ReportingManager,
                designation = profile.Designation,
                dateOfJoin = profile.DateOfJoin.ToString("dd-MMM-yyyy"),
                workType = profile.WorkType,
                seatingLocation = profile.SeatingLocation,
                qid = profile.QID,
                passportNumber = profile.PassportNumber,
                nationality = profile.Nationality,
                bankName = profile.BankName,
                accountNumber = profile.AccountNumber,
                currentSalary = profile.MonthlyGrossSalary
            });
        }

        // POST: HRLetters/HRLetter/Submit
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Submit(HRLetterRequestViewModel vm)
        {
            if (CurrentEmpSysId <= 0)
                return RedirectToPage("/Account/Login", new { area = "Identity" });

            if (!IsHrAdmin) vm.EmpSysId = CurrentEmpSysId;

            // Server-side conditional validation
            if (vm.LetterCategory == "Salary Certificate")
            {
                if (string.IsNullOrWhiteSpace(vm.Purpose))
                    ModelState.AddModelError(nameof(vm.Purpose), "Purpose is mandatory for Salary Certificates.");

                if (string.Equals(vm.Purpose, "Other", StringComparison.OrdinalIgnoreCase) && string.IsNullOrWhiteSpace(vm.PurposeOther))
                    ModelState.AddModelError(nameof(vm.PurposeOther), "Please specify the purpose when 'Other' is selected.");

                if (string.IsNullOrWhiteSpace(vm.BankName))
                    ModelState.AddModelError(nameof(vm.BankName), "Bank Name / Addressee is mandatory.");

                if (vm.SalaryCertSubType == "BankLoan")
                {
                    if (string.IsNullOrWhiteSpace(vm.AccountNumber))
                        ModelState.AddModelError(nameof(vm.AccountNumber), "Account Number is mandatory for Bank Loan Salary Certificates.");
                    if (!vm.CurrentSalary.HasValue || vm.CurrentSalary.Value <= 0)
                        ModelState.AddModelError(nameof(vm.CurrentSalary), "Current Salary in QAR is mandatory.");
                }
            }
            else if (vm.LetterCategory == "Employment Certificate")
            {
                if (string.IsNullOrWhiteSpace(vm.Addressee))
                    ModelState.AddModelError(nameof(vm.Addressee), "Addressee is mandatory for Employment Certificates.");
                if (string.IsNullOrWhiteSpace(vm.Purpose))
                    ModelState.AddModelError(nameof(vm.Purpose), "Type/Purpose is mandatory for Employment Certificates.");
                if (string.Equals(vm.Purpose, "Others", StringComparison.OrdinalIgnoreCase) && string.IsNullOrWhiteSpace(vm.PurposeOther))
                    ModelState.AddModelError(nameof(vm.PurposeOther), "Please specify the purpose.");
                if (string.Equals(vm.Purpose, "Visa Purpose", StringComparison.OrdinalIgnoreCase))
                {
                    if (string.IsNullOrWhiteSpace(vm.VisaCountry))
                        ModelState.AddModelError(nameof(vm.VisaCountry), "Destination Country / Embassy is mandatory for Visa Purpose.");
                    if (string.IsNullOrWhiteSpace(vm.VisaType))
                        ModelState.AddModelError(nameof(vm.VisaType), "Visa Type is mandatory for Visa Purpose.");
                }
            }
            else if (vm.LetterCategory == "No Objection Certificate")
            {
                if (string.IsNullOrWhiteSpace(vm.Addressee))
                    ModelState.AddModelError(nameof(vm.Addressee), "Addressee is mandatory for No Objection Certificate.");
                if (string.IsNullOrWhiteSpace(vm.NocType))
                    ModelState.AddModelError(nameof(vm.NocType), "Please select the NOC purpose type.");
                vm.Purpose = vm.NocType ?? "No Objection Certificate";
            }
            else if (vm.LetterCategory == "Experience Letter")
            {
                vm.Purpose = "Experience Letter";
                if (string.IsNullOrWhiteSpace(vm.Addressee))
                    vm.Addressee = "TO WHOM IT MAY CONCERN";
            }

            if (!ModelState.IsValid)
            {
                var profile = await _requestService.GetEmployeeProfileAsync(vm.EmpSysId);
                if (profile != null)
                {
                    vm.EmpId = profile.EmpId;
                    vm.EmployeeName = profile.FullName;
                    vm.Department = profile.Department;
                    vm.ReportingManager = profile.ReportingManager;
                    vm.Designation = profile.Designation;
                    vm.DateOfJoin = profile.DateOfJoin.ToString("dd-MMM-yyyy");
                    vm.WorkType = profile.WorkType;
                    vm.SeatingLocation = profile.SeatingLocation;
                    vm.QID = profile.QID;
                    vm.PassportNumber = profile.PassportNumber;
                    vm.Nationality = profile.Nationality;
                }
                vm.CanSelectEmployee = IsHrAdmin;
                if (IsHrAdmin)
                {
                    ViewBag.Employees = await _hrmContext.HrEmpGenInfo.AsNoTracking()
                        .Where(e => e.CurrStat == 1)
                        .OrderBy(e => e.FirstName)
                        .Select(e => new { e.EmpSysId, Name = e.EmpId + " - " + e.FirstName + " " + e.LastName })
                        .ToListAsync();
                }
                return View("Create", vm);
            }

            var req = await _requestService.CreateRequestAsync(vm, CurrentEmpSysId);
            return RedirectToAction(nameof(Details), new { id = req.RequestId })
                .WithSuccess("HR Letter Submitted", $"Your request ({req.RefNo}) has been submitted and routed to {req.CurrentStepName}.");
        }

        // GET: HRLetters/HRLetter/Pending
        public async Task<IActionResult> Pending(bool showAllPending = false)
        {
            if (CurrentEmpSysId <= 0)
                return RedirectToPage("/Account/Login", new { area = "Identity" });

            var pending = await _requestService.GetPendingApprovalsForUserAsync(CurrentEmpSysId, showAllPending && IsHrAdmin);
            ViewBag.IsHrAdmin = IsHrAdmin;
            ViewBag.ShowAllPending = showAllPending && IsHrAdmin;
            return View(pending);
        }

        // GET: HRLetters/HRLetter/Details/{id}
        public async Task<IActionResult> Details(int id)
        {
            if (CurrentEmpSysId <= 0)
                return RedirectToPage("/Account/Login", new { area = "Identity" });

            var vm = await _requestService.GetRequestDetailsAsync(id, CurrentEmpSysId, IsHrAdmin);
            if (vm == null) return NotFound();

            PopulateAdminFlags(vm);
            return View(vm);
        }

        // GET: HRLetters/HRLetter/Timeline/{id}
        [HttpGet]
        public async Task<IActionResult> Timeline(int id)
        {
            if (CurrentEmpSysId <= 0)
                return Unauthorized();

            var vm = await _requestService.GetRequestDetailsAsync(id, CurrentEmpSysId, IsHrAdmin);
            if (vm != null) PopulateAdminFlags(vm);
            return PartialView("_HRLetter_Timeline", vm);
        }

        private void PopulateAdminFlags(HRLetterDetailsViewModel vm)
        {
            if (vm?.Request == null) return;
            vm.IsAdmin = (CurrentGrpId == 1);
            vm.CanAdminAct = vm.IsAdmin
                && vm.Request.CurrentApproverEmpId.HasValue
                && (vm.Request.WfStatus == "Pending"
                    || vm.Request.WfStatus == "In Progress"
                    || vm.Request.WfStatus == "HR Task Pending");
        }

        // POST: HRLetters/HRLetter/AdminApproveBehalf
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> AdminApproveBehalf([FromBody] HRLetterAdminBehalfRequest req)
        {
            try
            {
                if (CurrentGrpId != 1)
                    return Json(new { success = false, message = "Access denied. Only Administrators (Admin Group) can approve on behalf of an approver." });

                if (req == null || req.RequestId <= 0)
                    return Json(new { success = false, message = "Invalid HR Letter request reference." });

                var letterReq = await _db.HRLetterRequests.AsNoTracking()
                    .FirstOrDefaultAsync(r => r.RequestId == req.RequestId && r.RecStat == 1);
                if (letterReq == null)
                    return Json(new { success = false, message = "HR Letter request not found." });

                string approver = !string.IsNullOrWhiteSpace(req.ApproverName) ? req.ApproverName.Trim() : "Approver";
                bool isWorkTask = string.Equals(letterReq.WfStatus, "HR Task Pending", StringComparison.OrdinalIgnoreCase);

                string comment = isWorkTask
                    ? $"System has completed task Behalf of {approver}"
                    : $"System has approved Behalf of {approver}";
                if (!string.IsNullOrWhiteSpace(req.Remarks))
                    comment += $" - {req.Remarks.Trim()}";

                var (success, message) = isWorkTask
                    ? await _workflowService.CompleteWorkTaskAsync(req.RequestId, comment, CurrentEmpSysId, CurrentUserFullName)
                    : await _workflowService.ProcessActionAsync(req.RequestId, true, comment, CurrentEmpSysId, CurrentUserFullName, isHrAdmin: true);

                return Json(new { success, message });
            }
            catch (Exception ex)
            {
                return Json(new { success = false, message = ex.Message });
            }
        }

        // POST: HRLetters/HRLetter/AdminRejectBehalf
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> AdminRejectBehalf([FromBody] HRLetterAdminBehalfRequest req)
        {
            try
            {
                if (CurrentGrpId != 1)
                    return Json(new { success = false, message = "Access denied. Only Administrators (Admin Group) can reject on behalf of an approver." });

                if (req == null || req.RequestId <= 0)
                    return Json(new { success = false, message = "Invalid HR Letter request reference." });

                string approver = !string.IsNullOrWhiteSpace(req.ApproverName) ? req.ApproverName.Trim() : "Approver";
                string comment = $"System has rejected Behalf of {approver}";
                if (!string.IsNullOrWhiteSpace(req.Remarks))
                    comment += $" - {req.Remarks.Trim()}";

                var (success, message) = await _workflowService.ProcessActionAsync(
                    req.RequestId, false, comment, CurrentEmpSysId, CurrentUserFullName, isHrAdmin: true);

                return Json(new { success, message });
            }
            catch (Exception ex)
            {
                return Json(new { success = false, message = ex.Message });
            }
        }

        // POST: HRLetters/HRLetter/SendApproverReminder
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SendApproverReminder([FromBody] HRLetterAdminReminderRequest req)
        {
            try
            {
                if (CurrentGrpId != 1)
                    return Json(new { success = false, message = "Access denied. Only Administrators (Admin Group) can send reminder emails." });

                if (req == null || req.RequestId <= 0)
                    return Json(new { success = false, message = "Invalid HR Letter request reference." });

                var (success, message) = await _workflowService.SendApproverReminderAsync(req.RequestId);
                return Json(new { success, message });
            }
            catch (Exception ex)
            {
                return Json(new { success = false, message = ex.Message });
            }
        }

        // POST: HRLetters/HRLetter/Approve
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Approve(int id, bool approved, string comments)
        {
            if (CurrentEmpSysId <= 0)
                return RedirectToPage("/Account/Login", new { area = "Identity" });

            var (success, message) = await _workflowService.ProcessActionAsync(
                id, approved, comments, CurrentEmpSysId, CurrentUserFullName, IsHrAdmin);

            if (!success)
                return RedirectToAction(nameof(Details), new { id }).WithDanger("Approval Error", message);

            return RedirectToAction(nameof(Pending)).WithSuccess("HR Letter Workflow", message);
        }

        // POST: HRLetters/HRLetter/CompleteTask
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CompleteTask(int id, string comments)
        {
            if (CurrentEmpSysId <= 0)
                return RedirectToPage("/Account/Login", new { area = "Identity" });

            var (success, message) = await _workflowService.CompleteWorkTaskAsync(
                id, comments, CurrentEmpSysId, CurrentUserFullName);

            if (!success)
                return RedirectToAction(nameof(Details), new { id }).WithDanger("Task Error", message);

            return RedirectToAction(nameof(Details), new { id }).WithSuccess("Work Task Completed", message);
        }

        // GET: HRLetters/HRLetter/Download/{id}
        public async Task<IActionResult> Download(int id)
        {
            if (CurrentEmpSysId <= 0)
                return RedirectToPage("/Account/Login", new { area = "Identity" });

            var req = await _db.HRLetterRequests
                .Include(r => r.Template)
                .FirstOrDefaultAsync(r => r.RequestId == id && r.RecStat == 1);

            if (req == null) return NotFound();

            bool canDownload = req.WfStatus == "Completed" || req.WfStatus == "HR Task Pending" || IsHrAdmin;
            if (!canDownload)
                return RedirectToAction(nameof(Details), new { id }).WithWarning("Not Ready", "Letter download is available once approvals are completed.");

            var profile = await _requestService.GetEmployeeProfileAsync(req.EmpSysId);
            var bytes = _templateService.GenerateDocx(req, req.Template, profile);
            var safeRef = (req.RefNo ?? $"Letter_{req.RequestId}").Replace("/", "_");
            var fileName = $"{safeRef}_{profile?.EmpId ?? req.EmpSysId.ToString()}.docx";

            return File(bytes, "application/vnd.openxmlformats-officedocument.wordprocessingml.document", fileName);
        }

        // GET: HRLetters/HRLetter/PreviewPdf/{id}
        [HttpGet]
        public async Task<IActionResult> PreviewPdf(int id, bool download = false)
        {
            if (CurrentEmpSysId <= 0)
                return RedirectToPage("/Account/Login", new { area = "Identity" });

            var req = await _db.HRLetterRequests
                .Include(r => r.Template)
                .FirstOrDefaultAsync(r => r.RequestId == id && r.RecStat == 1);

            if (req == null) return NotFound();

            bool canDownload = req.WfStatus == "Completed" || req.WfStatus == "HR Task Pending" || IsHrAdmin;
            if (!canDownload)
                return RedirectToAction(nameof(Details), new { id }).WithWarning("Not Ready", "PDF preview is available once approvals are completed.");

            var profile = await _requestService.GetEmployeeProfileAsync(req.EmpSysId);
            var bytes = _templateService.GeneratePdf(req, req.Template, profile);
            var safeRef = (req.RefNo ?? $"Letter_{req.RequestId}").Replace("/", "_");
            var fileName = $"{safeRef}_{profile?.EmpId ?? req.EmpSysId.ToString()}.pdf";

            if (download)
            {
                return File(bytes, "application/pdf", fileName);
            }

            Response.Headers["Content-Disposition"] = $"inline; filename=\"{fileName}\"";
            return File(bytes, "application/pdf");
        }
    }
}
