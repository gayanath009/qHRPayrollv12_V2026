using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using qHRM.Areas.HRLetters.Data;
using qHRM.Areas.HRLetters.ViewModels;
using qHRM.Models;

namespace qHRM.Areas.HRLetters.Services
{
    public interface IHRRequestService
    {
        Task<EmployeeLetterProfileDto> GetEmployeeProfileAsync(int empSysId);
        Task<HRLetterRequest> CreateRequestAsync(HRLetterRequestViewModel vm, int createdByEmpId);
        Task<List<HRLetterListItemViewModel>> GetRequestsForEmployeeAsync(int empSysId);
        Task<List<HRLetterListItemViewModel>> GetAllRequestsAsync();
        Task<List<HRLetterListItemViewModel>> GetPendingApprovalsForUserAsync(int approverEmpId, bool isHrAdmin = false);
        Task<HRLetterDetailsViewModel> GetRequestDetailsAsync(int requestId, int currentEmpId, bool isHrAdmin = false);
        (string TemplateCode, string WfCode) ResolveTemplateAndWorkflow(HRLetterRequestViewModel vm);
    }

    public class HRRequestService : IHRRequestService
    {
        private readonly HRLetterDbContext _db;
        private readonly qHRMasterContext _hrmContext;
        private readonly IHRTemplateService _templateService;
        private readonly IHRWorkflowService _workflowService;

        public HRRequestService(
            HRLetterDbContext db,
            qHRMasterContext hrmContext,
            IHRTemplateService templateService,
            IHRWorkflowService workflowService)
        {
            _db = db;
            _hrmContext = hrmContext;
            _templateService = templateService;
            _workflowService = workflowService;
        }

        public async Task<EmployeeLetterProfileDto> GetEmployeeProfileAsync(int empSysId)
        {
            var emp = await _hrmContext.HrEmpGenInfo.AsNoTracking()
                .FirstOrDefaultAsync(e => e.EmpSysId == empSysId);
            if (emp == null) return null;

            var job = await _hrmContext.HrEmpJobAssign.AsNoTracking()
                .Where(j => j.EmpSysId == empSysId && j.WkStat == 1)
                .OrderByDescending(j => j.StDate)
                .FirstOrDefaultAsync()
                ?? await _hrmContext.HrEmpJobAssign.AsNoTracking()
                .Where(j => j.EmpSysId == empSysId)
                .OrderByDescending(j => j.StDate)
                .FirstOrDefaultAsync();

            string deptName = string.Empty;
            string desigName = string.Empty;
            int? rptMgrId = null;
            string rptMgrName = string.Empty;

            if (job != null)
            {
                var dept = await _hrmContext.OrgDepartment.AsNoTracking()
                    .FirstOrDefaultAsync(d => d.DeptId == job.DeptId);
                deptName = dept?.NameEng ?? string.Empty;

                var desig = await _hrmContext.OrgDesignation.AsNoTracking()
                    .FirstOrDefaultAsync(d => d.DesigId == job.DesigId);
                desigName = desig?.NameEng ?? string.Empty;

                if (job.RptMngId.HasValue && job.RptMngId.Value > 0)
                {
                    rptMgrId = job.RptMngId.Value;
                    var mgr = await _hrmContext.HrEmpGenInfo.AsNoTracking()
                        .FirstOrDefaultAsync(m => m.EmpSysId == rptMgrId.Value);
                    rptMgrName = mgr?.FullName?.Trim() ?? string.Empty;
                }
            }

            string nationality = string.Empty;
            if (emp.NltyId > 0)
            {
                var nlty = await _hrmContext.OrgNationality.AsNoTracking()
                    .FirstOrDefaultAsync(n => n.NltyId == emp.NltyId);
                nationality = nlty?.NltyNameEng ?? string.Empty;
            }

            string workType = emp.EmpType ?? string.Empty;
            if (emp.WrktypId.HasValue && emp.WrktypId.Value > 0)
            {
                var wt = await _hrmContext.OrgWrkType.AsNoTracking()
                    .FirstOrDefaultAsync(w => w.WrktypId == emp.WrktypId.Value);
                if (wt != null && !string.IsNullOrWhiteSpace(wt.NameEng))
                    workType = wt.NameEng;
            }

            // Bank Account (prefer active salary account)
            var bank = await _hrmContext.HrEmpBankAcct.AsNoTracking()
                .Where(b => b.EmpSysId == empSysId && b.RecStat == 1)
                .OrderByDescending(b => b.SlryAcct)
                .ThenByDescending(b => b.AcctId)
                .FirstOrDefaultAsync();

            // Active Salary Structure (Monthly Gross Salary)
            var slry = await _hrmContext.HrPrEmpSlryStruc.AsNoTracking()
                .Where(s => s.EmpSysId == empSysId && s.RecStat == 1)
                .OrderByDescending(s => s.SlStrcId)
                .FirstOrDefaultAsync();

            decimal grossSalary = 0m;
            if (slry != null)
            {
                grossSalary = slry.Basic
                    + slry.HrAlwnc
                    + slry.TrnsAlwnc
                    + slry.Tra
                    + slry.PstnAlwnc
                    + slry.MedAlwnc
                    + slry.MobAlwnc
                    + slry.SpcAlwnc
                    + slry.PrfmAlwnc
                    + slry.OthrAlwnc
                    + slry.ProjAlwnc;
            }

            return new EmployeeLetterProfileDto
            {
                EmpSysId = emp.EmpSysId,
                EmpId = emp.EmpId,
                FullName = emp.FullName?.Trim() ?? string.Empty,
                CourtesyTitle = emp.Title,
                Gender = emp.Gender,
                Department = deptName,
                Designation = desigName,
                ReportingManagerId = rptMgrId,
                ReportingManager = rptMgrName,
                DateOfJoin = emp.JoinedDate,
                WorkType = workType,
                SeatingLocation = emp.SeatingLocation ?? string.Empty,
                QID = emp.PmtId ?? string.Empty,
                PassportNumber = emp.PstNo ?? string.Empty,
                Nationality = nationality,
                BankName = bank?.BankName ?? string.Empty,
                AccountNumber = bank?.AcctNo ?? string.Empty,
                MonthlyGrossSalary = grossSalary
            };
        }

        public (string TemplateCode, string WfCode) ResolveTemplateAndWorkflow(HRLetterRequestViewModel vm)
        {
            if (vm.LetterCategory == "Salary Certificate")
            {
                if (string.Equals(vm.SalaryCertSubType, "BankGeneric", StringComparison.OrdinalIgnoreCase))
                    return ("SAL_BANK_GEN", "HRL_STANDARD");

                return ("SAL_BANK_LOAN", "HRL_SAL_LOAN");
            }

            if (vm.LetterCategory == "Employment Certificate")
            {
                if (vm.RequiresPoloOwwa)
                    return ("EMP_POLO_OWWA", "HRL_STANDARD");

                if (string.Equals(vm.Purpose, "Visa Purpose", StringComparison.OrdinalIgnoreCase))
                {
                    var wf = string.Equals(vm.SignatureFlow, "AUTH_SIGNATORY", StringComparison.OrdinalIgnoreCase)
                        ? "HRL_VISA_AUTH"
                        : "HRL_STANDARD";
                    return ("EMP_VISA", wf);
                }

                if (string.Equals(vm.Purpose, "General", StringComparison.OrdinalIgnoreCase)
                    && string.Equals(vm.Addressee?.Trim(), "TO WHOM IT MAY CONCERN", StringComparison.OrdinalIgnoreCase))
                    return ("EMP_TWIMC", "HRL_STANDARD");

                return ("EMP_GEN", "HRL_STANDARD");
            }

            if (vm.LetterCategory == "No Objection Certificate")
                return ("NOC_GEN", "HRL_STANDARD");

            if (vm.LetterCategory == "Experience Letter")
                return ("EXP_LTR", "HRL_STANDARD");

            return ("EMP_GEN", "HRL_STANDARD");
        }

        public async Task<HRLetterRequest> CreateRequestAsync(HRLetterRequestViewModel vm, int createdByEmpId)
        {
            var (templateCode, wfCode) = ResolveTemplateAndWorkflow(vm);

            var template = await _db.HRLetterTemplates
                .FirstOrDefaultAsync(t => t.TemplateCode == templateCode && t.RecStat == 1)
                ?? await _db.HRLetterTemplates.FirstAsync(t => t.RecStat == 1);

            var year = DateTime.Now.Year;
            var yearCount = await _db.HRLetterRequests.CountAsync(r => r.CrtDateTime.Year == year);
            var refNo = $"QCS/HR/{year}/{(yearCount + 1):D4}";

            var request = new HRLetterRequest
            {
                RefNo = refNo,
                EmpSysId = vm.EmpSysId,
                TemplateId = template.TemplateId,
                LetterCategory = vm.LetterCategory,
                Purpose = vm.Purpose ?? vm.LetterCategory,
                PurposeOther = vm.PurposeOther,
                Addressee = !string.IsNullOrWhiteSpace(vm.Addressee) ? vm.Addressee : vm.BankName,
                BankName = vm.BankName,
                BankAddress = vm.BankAddress,
                AccountNumber = vm.AccountNumber,
                CurrentSalary = vm.CurrentSalary,
                LoanAmount = vm.LoanAmount,
                CurrentLoanBalance = vm.CurrentLoanBalance,
                SettlementInfo = vm.SettlementInfo,
                VisaCountry = vm.VisaCountry,
                VisaType = vm.VisaType,
                SignatureFlow = vm.SignatureFlow,
                RequiresPoloOwwa = vm.RequiresPoloOwwa,
                IncludeSalary = vm.IncludeSalary,
                NocType = vm.NocType,
                TravelFromDate = vm.TravelFromDate,
                TravelToDate = vm.TravelToDate,
                LastWorkingDay = vm.LastWorkingDay,
                AdditionalNotes = vm.AdditionalNotes,
                FieldsJson = JsonSerializer.Serialize(vm),
                WfCode = wfCode,
                WfStatus = "Pending",
                CurrentStepNo = 1,
                RecStat = 1,
                CrtBy = createdByEmpId,
                CrtDateTime = DateTime.Now
            };

            _db.HRLetterRequests.Add(request);
            await _db.SaveChangesAsync();

            var profile = await GetEmployeeProfileAsync(vm.EmpSysId);
            await _workflowService.StartWorkflowAsync(request, profile?.ReportingManagerId, createdByEmpId, profile?.FullName);

            return request;
        }

        public async Task<List<HRLetterListItemViewModel>> GetRequestsForEmployeeAsync(int empSysId)
        {
            var list = await _db.HRLetterRequests
                .Include(r => r.Template)
                .Where(r => r.RecStat == 1 && r.EmpSysId == empSysId)
                .OrderByDescending(r => r.RequestId)
                .ToListAsync();

            return await MapToListViewModelsAsync(list);
        }

        public async Task<List<HRLetterListItemViewModel>> GetAllRequestsAsync()
        {
            var list = await _db.HRLetterRequests
                .Include(r => r.Template)
                .Where(r => r.RecStat == 1)
                .OrderByDescending(r => r.RequestId)
                .ToListAsync();

            return await MapToListViewModelsAsync(list);
        }

        public async Task<List<HRLetterListItemViewModel>> GetPendingApprovalsForUserAsync(int approverEmpId, bool isHrAdmin = false)
        {
            var query = _db.HRLetterRequests
                .Include(r => r.Template)
                .Where(r => r.RecStat == 1 && (r.WfStatus == "Pending" || r.WfStatus == "In Progress" || r.WfStatus == "HR Task Pending"));

            if (!isHrAdmin)
            {
                query = query.Where(r => r.CurrentApproverEmpId == approverEmpId);
            }

            var list = await query.OrderByDescending(r => r.RequestId).ToListAsync();
            return await MapToListViewModelsAsync(list);
        }

        public async Task<HRLetterDetailsViewModel> GetRequestDetailsAsync(int requestId, int currentEmpId, bool isHrAdmin = false)
        {
            var request = await _db.HRLetterRequests
                .Include(r => r.Template)
                .Include(r => r.History)
                .FirstOrDefaultAsync(r => r.RequestId == requestId && r.RecStat == 1);

            if (request == null) return null;

            var profile = await GetEmployeeProfileAsync(request.EmpSysId);
            var steps = await _workflowService.GetWorkflowStepsPreviewAsync(request, profile?.ReportingManagerId);

            string currentApproverName = await GetEmpNameAsync(request.CurrentApproverEmpId);
            string hrAssistantName = await GetEmpNameAsync(request.HrAssistantEmpId);

            bool isPendingApproval = (request.WfStatus == "Pending" || request.WfStatus == "In Progress")
                                  && (request.CurrentApproverEmpId == currentEmpId || isHrAdmin);

            bool isPendingWorkTask = request.WfStatus == "HR Task Pending"
                                  && (request.CurrentApproverEmpId == currentEmpId || request.HrAssistantEmpId == currentEmpId || isHrAdmin);

            bool canDownload = request.WfStatus == "Completed"
                            || request.WfStatus == "HR Task Pending"
                            || isHrAdmin;

            return new HRLetterDetailsViewModel
            {
                Request = request,
                Employee = profile,
                CurrentApproverName = currentApproverName,
                HrAssistantName = hrAssistantName,
                RenderedLetterText = _templateService.RenderLetterText(request, request.Template, profile),
                History = request.History.OrderBy(h => h.ActionDateTime).ToList(),
                WorkflowSteps = steps,
                CanApprove = isPendingApproval,
                CanCompleteWorkTask = isPendingWorkTask,
                CanDownloadLetter = canDownload
            };
        }

        private async Task<List<HRLetterListItemViewModel>> MapToListViewModelsAsync(List<HRLetterRequest> requests)
        {
            if (!requests.Any()) return new List<HRLetterListItemViewModel>();

            var empIds = requests.Select(r => r.EmpSysId)
                .Concat(requests.Where(r => r.CurrentApproverEmpId.HasValue).Select(r => r.CurrentApproverEmpId.Value))
                .Distinct()
                .ToList();

            var emps = await _hrmContext.HrEmpGenInfo.AsNoTracking()
                .Where(e => empIds.Contains(e.EmpSysId))
                .ToDictionaryAsync(e => e.EmpSysId);

            var jobs = await _hrmContext.HrEmpJobAssign.AsNoTracking()
                .Where(j => empIds.Contains(j.EmpSysId) && j.WkStat == 1)
                .ToListAsync();

            var deptIds = jobs.Select(j => j.DeptId).Distinct().ToList();
            var desigIds = jobs.Select(j => j.DesigId).Distinct().ToList();

            var depts = await _hrmContext.OrgDepartment.AsNoTracking()
                .Where(d => deptIds.Contains(d.DeptId))
                .ToDictionaryAsync(d => d.DeptId, d => d.NameEng);

            var desigs = await _hrmContext.OrgDesignation.AsNoTracking()
                .Where(d => desigIds.Contains(d.DesigId))
                .ToDictionaryAsync(d => d.DesigId, d => d.NameEng);

            var result = new List<HRLetterListItemViewModel>();
            foreach (var r in requests)
            {
                emps.TryGetValue(r.EmpSysId, out var emp);
                var job = jobs.Where(j => j.EmpSysId == r.EmpSysId).OrderByDescending(j => j.StDate).FirstOrDefault();
                string deptName = (job != null && depts.TryGetValue(job.DeptId, out var dn)) ? dn : string.Empty;
                string desigName = (job != null && desigs.TryGetValue(job.DesigId, out var dgn)) ? dgn : string.Empty;

                string approverName = string.Empty;
                if (r.CurrentApproverEmpId.HasValue && emps.TryGetValue(r.CurrentApproverEmpId.Value, out var appEmp))
                    approverName = appEmp.FullName?.Trim() ?? string.Empty;

                result.Add(new HRLetterListItemViewModel
                {
                    RequestId = r.RequestId,
                    RefNo = r.RefNo,
                    EmpSysId = r.EmpSysId,
                    EmpId = emp?.EmpId ?? string.Empty,
                    EmployeeName = emp?.FullName?.Trim() ?? $"Emp #{r.EmpSysId}",
                    Department = deptName,
                    Designation = desigName,
                    LetterCategory = r.LetterCategory,
                    TemplateName = r.Template?.TemplateName ?? r.LetterCategory,
                    Purpose = string.Equals(r.Purpose, "Other", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(r.PurposeOther)
                        ? $"Other: {r.PurposeOther}"
                        : r.Purpose,
                    Addressee = r.Addressee ?? r.BankName,
                    WfCode = r.WfCode,
                    WfStatus = r.WfStatus,
                    CurrentStepNo = r.CurrentStepNo,
                    CurrentStepName = r.CurrentStepName,
                    CurrentApproverEmpId = r.CurrentApproverEmpId,
                    CurrentApproverName = approverName,
                    IsWorkTaskDone = r.IsWorkTaskDone,
                    CrtDateTime = r.CrtDateTime,
                    CompletedDateTime = r.CompletedDateTime
                });
            }

            return result;
        }

        private async Task<string> GetEmpNameAsync(int? empSysId)
        {
            if (!empSysId.HasValue || empSysId.Value <= 0) return string.Empty;
            var emp = await _hrmContext.HrEmpGenInfo.AsNoTracking()
                .FirstOrDefaultAsync(e => e.EmpSysId == empSysId.Value);
            return emp?.FullName?.Trim() ?? string.Empty;
        }
    }
}
