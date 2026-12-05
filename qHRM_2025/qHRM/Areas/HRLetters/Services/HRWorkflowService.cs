using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using qHRM.Area.Config;
using qHRM.Areas.HRLetters.Data;
using qHRM.Areas.HRLetters.ViewModels;
using qHRM.Areas.Notify.Data;
using qHRM.Models;

namespace qHRM.Areas.HRLetters.Services
{
    public interface IHRWorkflowService
    {
        Task StartWorkflowAsync(HRLetterRequest request, int? reportingManagerEmpId, int submittedByEmpId, string submittedByName);
        Task<(bool Success, string Message)> ProcessActionAsync(int requestId, bool approved, string comments, int actionByEmpId, string actionByName, bool isHrAdmin = false);
        Task<(bool Success, string Message)> CompleteWorkTaskAsync(int requestId, string comments, int actionByEmpId, string actionByName);
        Task<(bool Success, string Message)> SendApproverReminderAsync(int requestId);
        Task<List<HRLetterWorkflowStepViewModel>> GetWorkflowStepsPreviewAsync(HRLetterRequest request, int? reportingManagerEmpId);
        Task<int> GetPendingCountForApproverAsync(int empSysId);
    }

    public class HRWorkflowService : IHRWorkflowService
    {
        private readonly HRLetterDbContext _db;
        private readonly qHRMasterContext _hrmContext;
        private readonly WorkflowNotificationService _notificationService;
        private readonly SysConfigContext _sysConfigContext;
        private readonly IServiceScopeFactory _scopeFactory;
        private readonly ILogger<HRWorkflowService> _logger;

        // Default Employee IDs (overridden dynamically from HrLvWfConfig)
        private const int DefaultHrManagerId = 6;     // Kaushalya Fonseka
        private const int DefaultFinanceHeadId = 452; // Ashhar Zaeem
        private const int DefaultCeoId = 11;          // Hasan Sayed
        private const int DefaultHrAssistantId = 259; // Zahra Nazurudeen

        public HRWorkflowService(
            HRLetterDbContext db,
            qHRMasterContext hrmContext,
            WorkflowNotificationService notificationService,
            SysConfigContext sysConfigContext,
            IServiceScopeFactory scopeFactory,
            ILogger<HRWorkflowService> logger)
        {
            _db = db;
            _hrmContext = hrmContext;
            _notificationService = notificationService;
            _sysConfigContext = sysConfigContext;
            _scopeFactory = scopeFactory;
            _logger = logger;
        }

        private class WfStepDef
        {
            public int StepNo { get; set; }
            public string StepName { get; set; }
            public int ApproverEmpId { get; set; }
            public bool IsWorkTask { get; set; }
        }

        private async Task<List<WfStepDef>> ResolveStepsAsync(string wfCode, int? reportingManagerEmpId, int requesterEmpId)
        {
            int hrMgrId = DefaultHrManagerId;
            int financeId = DefaultFinanceHeadId;
            int ceoId = DefaultCeoId;
            int hrAsstId = DefaultHrAssistantId;

            try
            {
                var cfg = await _hrmContext.HrLvWfConfig.AsNoTracking()
                    .FirstOrDefaultAsync(c => c.WfCode == wfCode && c.RecStat == 1 && c.IsEnabled);

                if (cfg != null && !string.IsNullOrWhiteSpace(cfg.ApproverConfig))
                {
                    using var doc = JsonDocument.Parse(cfg.ApproverConfig);
                    var root = doc.RootElement;
                    if (root.TryGetProperty("HrManagerEmpId", out var hrEl) && hrEl.TryGetInt32(out int v1) && v1 > 0) hrMgrId = v1;
                    if (root.TryGetProperty("FinanceEmpId", out var finEl) && finEl.TryGetInt32(out int v2) && v2 > 0) financeId = v2;
                    if (root.TryGetProperty("CeoEmpId", out var ceoEl) && ceoEl.TryGetInt32(out int v3) && v3 > 0) ceoId = v3;
                    if (root.TryGetProperty("HrAssistantEmpId", out var asstEl) && asstEl.TryGetInt32(out int v4) && v4 > 0) hrAsstId = v4;
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Error reading HrLvWfConfig for WfCode={WfCode}, falling back to defaults.", wfCode);
            }

            var rawSteps = new List<(string Name, int EmpId, bool IsWorkTask)>();

            if (string.Equals(wfCode, "HRL_SAL_LOAN", StringComparison.OrdinalIgnoreCase))
            {
                // Employee > HR Manager (Kaushalya) > Reporting Manager > Head of Finance (Ashhar) > CEO (Hasan) > HR Assistant Task (Zahra)
                rawSteps.Add(("HR Manager", hrMgrId, false));
                if (reportingManagerEmpId.HasValue && reportingManagerEmpId.Value > 0 && reportingManagerEmpId.Value != requesterEmpId)
                    rawSteps.Add(("Reporting Manager", reportingManagerEmpId.Value, false));
                rawSteps.Add(("Head of Finance", financeId, false));
                rawSteps.Add(("Chief Executive Officer", ceoId, false));
                rawSteps.Add(("HR Assistant Work Task", hrAsstId, true));
            }
            else if (string.Equals(wfCode, "HRL_VISA_AUTH", StringComparison.OrdinalIgnoreCase))
            {
                // Employee > Reporting Manager > HR Manager (Kaushalya) > CEO (Hasan) > HR Assistant Task (Zahra)
                if (reportingManagerEmpId.HasValue && reportingManagerEmpId.Value > 0 && reportingManagerEmpId.Value != requesterEmpId)
                    rawSteps.Add(("Reporting Manager", reportingManagerEmpId.Value, false));
                rawSteps.Add(("HR Manager", hrMgrId, false));
                rawSteps.Add(("Chief Executive Officer", ceoId, false));
                rawSteps.Add(("HR Assistant Work Task", hrAsstId, true));
            }
            else
            {
                // HRL_STANDARD: Employee > Reporting Manager > HR Manager (Kaushalya) > HR Assistant Task (Zahra)
                if (reportingManagerEmpId.HasValue && reportingManagerEmpId.Value > 0 && reportingManagerEmpId.Value != requesterEmpId)
                    rawSteps.Add(("Reporting Manager", reportingManagerEmpId.Value, false));
                rawSteps.Add(("HR Manager", hrMgrId, false));
                rawSteps.Add(("HR Assistant Work Task", hrAsstId, true));
            }

            // Number steps sequentially
            var steps = new List<WfStepDef>();
            int stepNo = 1;
            foreach (var s in rawSteps)
            {
                steps.Add(new WfStepDef
                {
                    StepNo = stepNo++,
                    StepName = s.Name,
                    ApproverEmpId = s.EmpId,
                    IsWorkTask = s.IsWorkTask
                });
            }
            return steps;
        }

        public async Task StartWorkflowAsync(HRLetterRequest request, int? reportingManagerEmpId, int submittedByEmpId, string submittedByName)
        {
            var steps = await ResolveStepsAsync(request.WfCode, reportingManagerEmpId, request.EmpSysId);
            var firstStep = steps.First();
            var taskStep = steps.LastOrDefault(s => s.IsWorkTask);

            request.CurrentStepNo = firstStep.StepNo;
            request.CurrentStepName = firstStep.StepName;
            request.CurrentApproverEmpId = firstStep.ApproverEmpId;
            request.HrAssistantEmpId = taskStep?.ApproverEmpId ?? DefaultHrAssistantId;
            request.WfStatus = firstStep.IsWorkTask ? "HR Task Pending" : "Pending";

            _db.HRLetterRequests.Update(request);
            _db.HRLetterWfHistories.Add(new HRLetterWfHistory
            {
                RequestId = request.RequestId,
                StepNo = 0,
                StepName = "Employee Request",
                ActionByEmpId = submittedByEmpId,
                ActionByName = submittedByName ?? $"Emp #{submittedByEmpId}",
                ActionStatus = "Submitted",
                Comments = $"Letter request submitted ({request.RefNo}). Routed to {firstStep.StepName}.",
                ActionDateTime = DateTime.Now
            });

            await _db.SaveChangesAsync();

            // Dispatch Stage 1 email + in-app alert in background so Submit returns immediately
            QueueStageAlertToApproverInBackground(request.RequestId, firstStep.StepName, firstStep.ApproverEmpId, firstStep.IsWorkTask);
        }

        public async Task<(bool Success, string Message)> ProcessActionAsync(int requestId, bool approved, string comments, int actionByEmpId, string actionByName, bool isHrAdmin = false)
        {
            var request = await _db.HRLetterRequests.FirstOrDefaultAsync(r => r.RequestId == requestId && r.RecStat == 1);
            if (request == null) return (false, "Request not found.");

            if (request.WfStatus != "Pending" && request.WfStatus != "In Progress")
                return (false, $"Request is currently '{request.WfStatus}' and cannot be approved/rejected.");

            if (!isHrAdmin && request.CurrentApproverEmpId != actionByEmpId)
                return (false, "You are not the assigned approver for the current step.");

            var rptMgrId = await GetReportingManagerIdAsync(request.EmpSysId);
            var steps = await ResolveStepsAsync(request.WfCode, rptMgrId, request.EmpSysId);
            string actedStepName = request.CurrentStepName ?? $"Step {request.CurrentStepNo}";

            _db.HRLetterWfHistories.Add(new HRLetterWfHistory
            {
                RequestId = request.RequestId,
                StepNo = request.CurrentStepNo,
                StepName = actedStepName,
                ActionByEmpId = actionByEmpId,
                ActionByName = actionByName ?? $"Emp #{actionByEmpId}",
                ActionStatus = approved ? "Approved" : "Rejected",
                Comments = comments,
                ActionDateTime = DateTime.Now
            });

            if (!approved)
            {
                request.WfStatus = "Rejected";
                request.CurrentApproverEmpId = null;
                request.MdfBy = actionByEmpId;
                request.MdfDateTime = DateTime.Now;
                _db.HRLetterRequests.Update(request);
                await _db.SaveChangesAsync();

                // Notify employee of rejection in background
                QueueOutcomeEmailToEmployeeInBackground(request.RequestId, isCompleted: false, stageName: actedStepName, comments: comments);
                return (true, "HR Letter request has been rejected.");
            }

            var nextStep = steps.FirstOrDefault(s => s.StepNo > request.CurrentStepNo);
            if (nextStep != null)
            {
                request.CurrentStepNo = nextStep.StepNo;
                request.CurrentStepName = nextStep.StepName;
                request.CurrentApproverEmpId = nextStep.ApproverEmpId;
                request.WfStatus = nextStep.IsWorkTask ? "HR Task Pending" : "In Progress";
            }
            else
            {
                request.WfStatus = "Completed";
                request.CurrentApproverEmpId = null;
                request.IsWorkTaskDone = true;
                request.CompletedDateTime = DateTime.Now;
            }

            request.MdfBy = actionByEmpId;
            request.MdfDateTime = DateTime.Now;
            _db.HRLetterRequests.Update(request);
            await _db.SaveChangesAsync();

            if (nextStep != null)
            {
                // Dispatch next stage email + in-app alert in background so Approve returns immediately
                QueueStageAlertToApproverInBackground(request.RequestId, nextStep.StepName, nextStep.ApproverEmpId, nextStep.IsWorkTask);
            }
            else
            {
                // Notify employee in background that letter request is completed
                QueueOutcomeEmailToEmployeeInBackground(request.RequestId, isCompleted: true, stageName: actedStepName, comments: comments);
            }

            return (true, nextStep != null
                ? $"Approved and routed to {nextStep.StepName}."
                : "Approved and completed.");
        }

        public async Task<(bool Success, string Message)> CompleteWorkTaskAsync(int requestId, string comments, int actionByEmpId, string actionByName)
        {
            var request = await _db.HRLetterRequests.FirstOrDefaultAsync(r => r.RequestId == requestId && r.RecStat == 1);
            if (request == null) return (false, "Request not found.");

            string taskStepName = request.CurrentStepName ?? "HR Assistant Work Task";
            string finalComments = string.IsNullOrWhiteSpace(comments) ? "Letter prepared and issued by HR Assistant." : comments;

            request.WfStatus = "Completed";
            request.IsWorkTaskDone = true;
            request.CurrentApproverEmpId = null;
            request.CompletedDateTime = DateTime.Now;
            request.MdfBy = actionByEmpId;
            request.MdfDateTime = DateTime.Now;

            _db.HRLetterRequests.Update(request);
            _db.HRLetterWfHistories.Add(new HRLetterWfHistory
            {
                RequestId = request.RequestId,
                StepNo = request.CurrentStepNo,
                StepName = taskStepName,
                ActionByEmpId = actionByEmpId,
                ActionByName = actionByName ?? $"Emp #{actionByEmpId}",
                ActionStatus = "Completed",
                Comments = finalComments,
                ActionDateTime = DateTime.Now
            });

            await _db.SaveChangesAsync();

            // Notify employee in background that HR Letter is ready / issued
            QueueOutcomeEmailToEmployeeInBackground(request.RequestId, isCompleted: true, stageName: taskStepName, comments: finalComments);

            return (true, "Work task completed and letter marked as issued.");
        }

        public async Task<(bool Success, string Message)> SendApproverReminderAsync(int requestId)
        {
            try
            {
                var request = await _db.HRLetterRequests.AsNoTracking()
                    .FirstOrDefaultAsync(r => r.RequestId == requestId && r.RecStat == 1);
                if (request == null)
                    return (false, "HR Letter request not found.");

                if (request.WfStatus != "Pending" && request.WfStatus != "In Progress" && request.WfStatus != "HR Task Pending")
                    return (false, $"Request is currently '{request.WfStatus}' and has no pending approver.");

                if (!request.CurrentApproverEmpId.HasValue || request.CurrentApproverEmpId.Value <= 0)
                    return (false, "No active approver is assigned to the current stage.");

                int approverEmpId = request.CurrentApproverEmpId.Value;
                bool isWorkTask = string.Equals(request.WfStatus, "HR Task Pending", StringComparison.OrdinalIgnoreCase);
                string stepName = request.CurrentStepName ?? (isWorkTask ? "HR Assistant Work Task" : $"Step {request.CurrentStepNo}");

                var (approverName, approverEmail) = await ResolveEmployeeNameAndEmailAsync(approverEmpId);
                if (string.IsNullOrWhiteSpace(approverEmail))
                    return (false, $"Approver '{approverName}' does not have an official Ofc_Email configured in HR_EmpJobAssign.");

                bool sent = await DispatchApproverEmailAndInAppAsync(request, stepName, approverEmpId, approverName, approverEmail, isWorkTask, isReminder: true);
                if (!sent)
                    return (false, $"Failed to send email via SMTP to {approverName} ({approverEmail}). Please verify SMTP settings in Config.");

                return (true, $"Reminder email successfully sent to {approverName} ({approverEmail}).");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error sending HR Letter approver reminder for RequestId={RequestId}", requestId);
                return (false, $"Error sending reminder email: {ex.Message}");
            }
        }

        public async Task<List<HRLetterWorkflowStepViewModel>> GetWorkflowStepsPreviewAsync(HRLetterRequest request, int? reportingManagerEmpId)
        {
            var steps = await ResolveStepsAsync(request.WfCode, reportingManagerEmpId, request.EmpSysId);
            var ids = steps.Select(s => s.ApproverEmpId).Distinct().ToList();
            var empNames = await _hrmContext.HrEmpGenInfo.AsNoTracking()
                .Where(e => ids.Contains(e.EmpSysId))
                .ToDictionaryAsync(e => e.EmpSysId, e => e.FullName.Trim());

            var result = new List<HRLetterWorkflowStepViewModel>();
            foreach (var s in steps)
            {
                string status;
                if (request.WfStatus == "Completed")
                {
                    status = "Completed";
                }
                else if (request.WfStatus == "Rejected")
                {
                    status = s.StepNo < request.CurrentStepNo ? "Completed"
                           : s.StepNo == request.CurrentStepNo ? "Rejected"
                           : "Upcoming";
                }
                else
                {
                    status = s.StepNo < request.CurrentStepNo ? "Completed"
                           : s.StepNo == request.CurrentStepNo ? "Current"
                           : "Upcoming";
                }

                result.Add(new HRLetterWorkflowStepViewModel
                {
                    StepNo = s.StepNo,
                    StepName = s.StepName,
                    ApproverEmpId = s.ApproverEmpId,
                    ApproverName = empNames.TryGetValue(s.ApproverEmpId, out var nm) ? nm : $"Emp #{s.ApproverEmpId}",
                    Status = status,
                    IsWorkTask = s.IsWorkTask
                });
            }
            return result;
        }

        public async Task<int> GetPendingCountForApproverAsync(int empSysId)
        {
            if (empSysId <= 0) return 0;
            return await _db.HRLetterRequests.AsNoTracking()
                .CountAsync(r => r.RecStat == 1
                              && r.CurrentApproverEmpId == empSysId
                              && (r.WfStatus == "Pending" || r.WfStatus == "In Progress" || r.WfStatus == "HR Task Pending"));
        }

        private async Task<int?> GetReportingManagerIdAsync(int empSysId)
        {
            var job = await _hrmContext.HrEmpJobAssign.AsNoTracking()
                .Where(j => j.EmpSysId == empSysId && j.WkStat == 1)
                .OrderByDescending(j => j.StDate)
                .FirstOrDefaultAsync();
            return job?.RptMngId;
        }

        private async Task<(string FullName, string OfficialEmail)> ResolveEmployeeNameAndEmailAsync(int empSysId)
        {
            var emp = await _hrmContext.HrEmpGenInfo.AsNoTracking()
                .FirstOrDefaultAsync(e => e.EmpSysId == empSysId);
            string fullName = emp?.FullName?.Trim();
            if (string.IsNullOrWhiteSpace(fullName))
                fullName = $"{emp?.FirstName} {emp?.LastName}".Trim();
            if (string.IsNullOrWhiteSpace(fullName))
                fullName = $"Employee #{empSysId}";

            string officialEmail = _notificationService != null
                ? await _notificationService.GetOfficialEmailAsync(empSysId, fullName)
                : string.Empty;

            return (fullName, officialEmail ?? string.Empty);
        }

        private void QueueStageAlertToApproverInBackground(int requestId, string stepName, int approverEmpId, bool isWorkTask)
        {
            var scopeFactory = _scopeFactory;
            var logger = _logger;
            _ = Task.Run(async () =>
            {
                try
                {
                    using var scope = scopeFactory.CreateScope();
                    var svc = scope.ServiceProvider.GetRequiredService<IHRWorkflowService>() as HRWorkflowService;
                    var db = scope.ServiceProvider.GetRequiredService<HRLetterDbContext>();
                    if (svc == null || db == null) return;

                    var req = await db.HRLetterRequests.AsNoTracking()
                        .FirstOrDefaultAsync(r => r.RequestId == requestId);
                    if (req == null) return;

                    await svc.TrySendStageAlertToApproverAsync(req, stepName, approverEmpId, isWorkTask, isReminder: false);
                }
                catch (Exception ex)
                {
                    logger?.LogWarning(ex, "Background HR Letter stage email failed for RequestId={RequestId}, Step={StepName}", requestId, stepName);
                }
            });
        }

        private void QueueOutcomeEmailToEmployeeInBackground(int requestId, bool isCompleted, string stageName, string comments)
        {
            var scopeFactory = _scopeFactory;
            var logger = _logger;
            _ = Task.Run(async () =>
            {
                try
                {
                    using var scope = scopeFactory.CreateScope();
                    var svc = scope.ServiceProvider.GetRequiredService<IHRWorkflowService>() as HRWorkflowService;
                    var db = scope.ServiceProvider.GetRequiredService<HRLetterDbContext>();
                    if (svc == null || db == null) return;

                    var req = await db.HRLetterRequests.AsNoTracking()
                        .FirstOrDefaultAsync(r => r.RequestId == requestId);
                    if (req == null) return;

                    await svc.TrySendOutcomeEmailToEmployeeAsync(req, isCompleted, stageName, comments);
                }
                catch (Exception ex)
                {
                    logger?.LogWarning(ex, "Background HR Letter outcome email failed for RequestId={RequestId}", requestId);
                }
            });
        }

        private async Task TrySendStageAlertToApproverAsync(HRLetterRequest request, string stepName, int approverEmpId, bool isWorkTask, bool isReminder)
        {
            try
            {
                var (approverName, approverEmail) = await ResolveEmployeeNameAndEmailAsync(approverEmpId);
                await DispatchApproverEmailAndInAppAsync(request, stepName, approverEmpId, approverName, approverEmail, isWorkTask, isReminder);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to send HR Letter stage alert for RequestId={RequestId}, Step={StepName}", request.RequestId, stepName);
            }
        }

        private async Task<bool> DispatchApproverEmailAndInAppAsync(
            HRLetterRequest request,
            string stepName,
            int approverEmpId,
            string approverName,
            string approverEmail,
            bool isWorkTask,
            bool isReminder)
        {
            var requester = await _hrmContext.HrEmpGenInfo.AsNoTracking()
                .FirstOrDefaultAsync(e => e.EmpSysId == request.EmpSysId);
            string requesterName = requester?.FullName?.Trim();
            if (string.IsNullOrWhiteSpace(requesterName))
                requesterName = $"Employee #{request.EmpSysId}";
            string requesterEmpId = requester?.EmpId ?? request.EmpSysId.ToString();
            string seatingLocation = string.IsNullOrWhiteSpace(requester?.SeatingLocation) ? "—" : requester.SeatingLocation.Trim();

            string deptName = "—";
            try
            {
                var job = await _hrmContext.HrEmpJobAssign.AsNoTracking()
                    .Where(j => j.EmpSysId == request.EmpSysId && j.WkStat == 1)
                    .OrderByDescending(j => j.StDate)
                    .FirstOrDefaultAsync();
                if (job != null && job.DeptId > 0)
                {
                    var dept = await _hrmContext.OrgDepartment.AsNoTracking()
                        .FirstOrDefaultAsync(d => d.DeptId == job.DeptId);
                    if (dept != null && !string.IsNullOrWhiteSpace(dept.NameEng))
                        deptName = dept.NameEng.Trim();
                }
            }
            catch { }

            string appBaseUrl = _notificationService?.GetAppBaseUrl() ?? "https://qhrm.qcs-qatar.com";
            string actionUrl = $"{appBaseUrl}/HRLetters/HRLetter/Details/{request.RequestId}";

            string prefix = isReminder ? "[Reminder] " : string.Empty;
            string actionHeading = isWorkTask ? "HR Letter Work Task Pending" : "HR Letter Approval Required";
            string subject = $"{prefix}{actionHeading}: {request.LetterCategory} – {requesterName} ({request.RefNo})";
            string inAppMsg = isWorkTask
                ? $"{requesterName}'s {request.LetterCategory} ({request.RefNo}) is approved and ready for issuance ({stepName})."
                : $"{requesterName} requested a {request.LetterCategory} ({request.RefNo}). Action required: {stepName}.";

            if (_notificationService != null)
            {
                try
                {
                    await _notificationService.PushInAppNotificationAsync(approverEmpId, subject, inAppMsg, request.RequestId, actionUrl);
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "In-app notification failed for HR Letter RequestId={RequestId}", request.RequestId);
                }
            }

            if (string.IsNullOrWhiteSpace(approverEmail) || _sysConfigContext == null)
            {
                _logger.LogWarning("Skipping HR Letter email for RequestId={RequestId}: no official Ofc_Email for EmpSysId={EmpSysId}.", request.RequestId, approverEmpId);
                return false;
            }

            string body = BuildApproverEmailHtml(
                actionHeading,
                stepName,
                approverName,
                requesterName,
                requesterEmpId,
                deptName,
                seatingLocation,
                request.RefNo,
                request.LetterCategory,
                request.Purpose,
                request.Addressee,
                actionUrl,
                isWorkTask,
                isReminder);

            int sentResult = await _sysConfigContext.SendEmailNotificationAsync(
                approverEmail, string.Empty, subject, body, string.Empty);

            return sentResult == 1;
        }

        private async Task TrySendOutcomeEmailToEmployeeAsync(HRLetterRequest request, bool isCompleted, string stageName, string comments)
        {
            try
            {
                var (empName, empEmail) = await ResolveEmployeeNameAndEmailAsync(request.EmpSysId);
                string appBaseUrl = _notificationService?.GetAppBaseUrl() ?? "https://qhrm.qcs-qatar.com";
                string actionUrl = $"{appBaseUrl}/HRLetters/HRLetter/Details/{request.RequestId}";

                string subject = isCompleted
                    ? $"HR Letter Ready / Issued: {request.LetterCategory} ({request.RefNo})"
                    : $"HR Letter Request Rejected: {request.LetterCategory} ({request.RefNo})";
                string inAppMsg = isCompleted
                    ? $"Your {request.LetterCategory} ({request.RefNo}) has been approved and issued."
                    : $"Your {request.LetterCategory} ({request.RefNo}) was rejected at {stageName}.";

                if (_notificationService != null)
                {
                    try
                    {
                        await _notificationService.PushInAppNotificationAsync(request.EmpSysId, subject, inAppMsg, request.RequestId, actionUrl);
                    }
                    catch { }
                }

                if (string.IsNullOrWhiteSpace(empEmail) || _sysConfigContext == null)
                    return;

                string body = BuildEmployeeOutcomeEmailHtml(
                    empName,
                    request.RefNo,
                    request.LetterCategory,
                    request.Purpose,
                    stageName,
                    comments,
                    actionUrl,
                    isCompleted);

                await _sysConfigContext.SendEmailNotificationAsync(empEmail, string.Empty, subject, body, string.Empty);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to send HR Letter outcome email to employee for RequestId={RequestId}", request.RequestId);
            }
        }

        private static string E(string val) => WebUtility.HtmlEncode(val ?? string.Empty);

        private static string BuildApproverEmailHtml(
            string heading,
            string stepName,
            string approverName,
            string requesterName,
            string requesterEmpId,
            string deptName,
            string seatingLocation,
            string refNo,
            string letterCategory,
            string purpose,
            string addressee,
            string actionUrl,
            bool isWorkTask,
            bool isReminder)
        {
            string intro = isReminder
                ? $"This is a friendly reminder that an HR Letter request is currently pending your action at stage <strong>{E(stepName)}</strong>."
                : isWorkTask
                    ? $"All approvals have been completed for the HR Letter request below. Please prepare and issue the letter."
                    : $"An HR Letter request has reached your approval queue and requires your review.";
            string btnLabel = isWorkTask ? "Open &amp; Complete HR Letter Task" : "Open &amp; Review HR Letter Request";

            return $@"<!DOCTYPE html>
<html>
<head><meta charset='utf-8'/><meta name='viewport' content='width=device-width, initial-scale=1.0'/></head>
<body style='margin:0;padding:0;background-color:#f8fafc;font-family:-apple-system,BlinkMacSystemFont,""Segoe UI"",Roboto,Helvetica,Arial,sans-serif;color:#1e293b;'>
<table width='100%' cellpadding='0' cellspacing='0' style='background-color:#f8fafc;padding:28px 15px;'>
  <tr><td align='center'>
    <table width='600' cellpadding='0' cellspacing='0' style='background-color:#ffffff;border-radius:12px;box-shadow:0 4px 20px rgba(0,0,0,0.06);border:1px solid #e2e8f0;overflow:hidden;max-width:600px;width:100%;'>
      <tr>
        <td style='background:linear-gradient(135deg, #540033 0%, #8a0c56 100%);padding:26px 32px;text-align:left;'>
          <h1 style='margin:0;font-size:21px;color:#ffffff;font-weight:700;'>{E(heading)}</h1>
          <p style='margin:6px 0 0 0;color:rgba(255,255,255,0.88);font-size:14px;'>Current Stage: <strong>{E(stepName)}</strong></p>
        </td>
      </tr>
      <tr>
        <td style='padding:28px 32px;'>
          <p style='margin:0 0 14px 0;font-size:15px;line-height:1.6;color:#334155;'>Dear <strong>{E(approverName)}</strong>,</p>
          <p style='margin:0 0 22px 0;font-size:15px;line-height:1.6;color:#334155;'>{intro}</p>
          <table width='100%' cellpadding='0' cellspacing='0' style='background-color:#f8fafc;border-radius:8px;border:1px solid #e2e8f0;margin-bottom:26px;'>
            <tr><td style='padding:12px 16px;border-bottom:1px solid #e2e8f0;font-size:13px;color:#64748b;font-weight:600;width:35%;'>Reference No</td><td style='padding:12px 16px;border-bottom:1px solid #e2e8f0;font-size:14px;color:#540033;font-weight:700;'>{E(refNo)}</td></tr>
            <tr><td style='padding:12px 16px;border-bottom:1px solid #e2e8f0;font-size:13px;color:#64748b;font-weight:600;'>Employee</td><td style='padding:12px 16px;border-bottom:1px solid #e2e8f0;font-size:14px;color:#0f172a;font-weight:700;'>{E(requesterName)} <span style='font-weight:normal;color:#64748b;'>(#{E(requesterEmpId)})</span></td></tr>
            <tr><td style='padding:12px 16px;border-bottom:1px solid #e2e8f0;font-size:13px;color:#64748b;font-weight:600;'>Department</td><td style='padding:12px 16px;border-bottom:1px solid #e2e8f0;font-size:14px;color:#0f172a;'>{E(deptName)}</td></tr>
            <tr><td style='padding:12px 16px;border-bottom:1px solid #e2e8f0;font-size:13px;color:#64748b;font-weight:600;'>Seating Location</td><td style='padding:12px 16px;border-bottom:1px solid #e2e8f0;font-size:14px;color:#0f172a;'>{E(seatingLocation)}</td></tr>
            <tr><td style='padding:12px 16px;border-bottom:1px solid #e2e8f0;font-size:13px;color:#64748b;font-weight:600;'>Letter Type</td><td style='padding:12px 16px;border-bottom:1px solid #e2e8f0;font-size:14px;color:#0f172a;font-weight:700;'>{E(letterCategory)}</td></tr>
            <tr><td style='padding:12px 16px;border-bottom:1px solid #e2e8f0;font-size:13px;color:#64748b;font-weight:600;'>Purpose</td><td style='padding:12px 16px;border-bottom:1px solid #e2e8f0;font-size:14px;color:#334155;'>{E(string.IsNullOrWhiteSpace(purpose) ? "—" : purpose)}</td></tr>
            <tr><td style='padding:12px 16px;font-size:13px;color:#64748b;font-weight:600;'>Addressee / Bank</td><td style='padding:12px 16px;font-size:14px;color:#334155;'>{E(string.IsNullOrWhiteSpace(addressee) ? "—" : addressee)}</td></tr>
          </table>
          <table width='100%' cellpadding='0' cellspacing='0' style='margin-bottom:20px;'>
            <tr><td align='center'>
              <a href='{E(actionUrl)}' target='_blank' style='display:inline-block;background:#540033;color:#ffffff;text-decoration:none;padding:13px 28px;border-radius:8px;font-weight:700;font-size:14px;'>{btnLabel}</a>
            </td></tr>
          </table>
          <p style='margin:0;font-size:12px;line-height:1.5;color:#64748b;text-align:center;'>Direct link: <a href='{E(actionUrl)}' style='color:#540033;'>{E(actionUrl)}</a></p>
        </td>
      </tr>
    </table>
  </td></tr>
</table>
</body>
</html>";
        }

        private static string BuildEmployeeOutcomeEmailHtml(
            string empName,
            string refNo,
            string letterCategory,
            string purpose,
            string stageName,
            string comments,
            string actionUrl,
            bool isCompleted)
        {
            string headerBg = isCompleted
                ? "linear-gradient(135deg, #15803d 0%, #16a34a 100%)"
                : "linear-gradient(135deg, #b91c1c 0%, #dc2626 100%)";
            string title = isCompleted ? "HR Letter Approved &amp; Issued" : "HR Letter Request Rejected";
            string message = isCompleted
                ? $"Your <strong>{E(letterCategory)}</strong> request (<strong>{E(refNo)}</strong>) has been completed and issued."
                : $"Your <strong>{E(letterCategory)}</strong> request (<strong>{E(refNo)}</strong>) was rejected at stage <strong>{E(stageName)}</strong>.";

            return $@"<!DOCTYPE html>
<html>
<head><meta charset='utf-8'/><meta name='viewport' content='width=device-width, initial-scale=1.0'/></head>
<body style='margin:0;padding:0;background-color:#f8fafc;font-family:-apple-system,BlinkMacSystemFont,""Segoe UI"",Roboto,Helvetica,Arial,sans-serif;color:#1e293b;'>
<table width='100%' cellpadding='0' cellspacing='0' style='background-color:#f8fafc;padding:28px 15px;'>
  <tr><td align='center'>
    <table width='600' cellpadding='0' cellspacing='0' style='background-color:#ffffff;border-radius:12px;border:1px solid #e2e8f0;overflow:hidden;max-width:600px;width:100%;'>
      <tr><td style='background:{headerBg};padding:26px 32px;'><h1 style='margin:0;font-size:21px;color:#ffffff;font-weight:700;'>{title}</h1></td></tr>
      <tr><td style='padding:28px 32px;'>
        <p style='margin:0 0 14px 0;font-size:15px;color:#334155;'>Dear <strong>{E(empName)}</strong>,</p>
        <p style='margin:0 0 20px 0;font-size:15px;line-height:1.6;color:#334155;'>{message}</p>
        {(string.IsNullOrWhiteSpace(comments) ? "" : $"<p style='margin:0 0 22px 0;padding:12px 16px;background:#f8fafc;border-left:4px solid #540033;font-size:14px;color:#334155;'><strong>Remarks:</strong> {E(comments)}</p>")}
        <table width='100%' cellpadding='0' cellspacing='0'><tr><td align='center'>
          <a href='{E(actionUrl)}' target='_blank' style='display:inline-block;background:#540033;color:#ffffff;text-decoration:none;padding:12px 26px;border-radius:8px;font-weight:700;font-size:14px;'>View Request Details</a>
        </td></tr></table>
      </td></tr>
    </table>
  </td></tr>
</table>
</body>
</html>";
        }
    }
}
