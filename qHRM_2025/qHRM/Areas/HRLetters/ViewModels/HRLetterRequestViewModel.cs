using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using qHRM.Areas.HRLetters.Data;

namespace qHRM.Areas.HRLetters.ViewModels
{
    public class EmployeeLetterProfileDto
    {
        public int EmpSysId { get; set; }
        public string EmpId { get; set; }
        public string FullName { get; set; }
        public string CourtesyTitle { get; set; }
        public string Gender { get; set; }
        public string Department { get; set; }
        public string Designation { get; set; }
        public int? ReportingManagerId { get; set; }
        public string ReportingManager { get; set; }
        public DateTime DateOfJoin { get; set; }
        public string WorkType { get; set; }
        public string SeatingLocation { get; set; }
        public string QID { get; set; }
        public string PassportNumber { get; set; }
        public string Nationality { get; set; }
        public string BankName { get; set; }
        public string AccountNumber { get; set; }
        public decimal MonthlyGrossSalary { get; set; }
    }

    public class HRLetterRequestViewModel
    {
        // Employee Auto-Fetched Info (Read-Only Display)
        public int EmpSysId { get; set; }
        public string EmpId { get; set; }
        public string EmployeeName { get; set; }
        public string Department { get; set; }
        public string ReportingManager { get; set; }
        public string Designation { get; set; }
        public string DateOfJoin { get; set; }
        public string WorkType { get; set; }
        public string SeatingLocation { get; set; }
        public string QID { get; set; }
        public string PassportNumber { get; set; }
        public string Nationality { get; set; }

        // Request Selection
        [Required(ErrorMessage = "Please select a letter category")]
        public string LetterCategory { get; set; } = "Salary Certificate";

        // Salary Certificate SubType: BankLoan | BankGeneric
        public string SalaryCertSubType { get; set; } = "BankLoan";

        [Required(ErrorMessage = "Please select a purpose")]
        [StringLength(150)]
        public string Purpose { get; set; }

        [StringLength(300)]
        public string PurposeOther { get; set; }

        // Bank / Salary Certificate Fields
        [StringLength(200)]
        public string BankName { get; set; }

        [StringLength(300)]
        public string BankAddress { get; set; }

        [StringLength(100)]
        public string AccountNumber { get; set; }

        public decimal? CurrentSalary { get; set; }
        public decimal? LoanAmount { get; set; }
        public decimal? CurrentLoanBalance { get; set; }

        [StringLength(150)]
        public string SettlementInfo { get; set; }

        // Employment Certificate Fields
        [StringLength(250)]
        public string Addressee { get; set; }

        [StringLength(150)]
        public string VisaCountry { get; set; }

        [StringLength(150)]
        public string VisaType { get; set; }

        // HR_SIGNATURE | AUTH_SIGNATORY
        public string SignatureFlow { get; set; } = "HR_SIGNATURE";

        public bool RequiresPoloOwwa { get; set; }
        public bool IncludeSalary { get; set; } = true;

        // NOC Fields
        [StringLength(100)]
        public string NocType { get; set; }
        public DateTime? TravelFromDate { get; set; }
        public DateTime? TravelToDate { get; set; }

        // Experience Letter Fields
        public DateTime? LastWorkingDay { get; set; }

        public string AdditionalNotes { get; set; }

        // Optional: Allow HR Admin to request on behalf of another employee
        public bool CanSelectEmployee { get; set; }
    }

    public class HRLetterListItemViewModel
    {
        public int RequestId { get; set; }
        public string RefNo { get; set; }
        public int EmpSysId { get; set; }
        public string EmpId { get; set; }
        public string EmployeeName { get; set; }
        public string Department { get; set; }
        public string Designation { get; set; }
        public string LetterCategory { get; set; }
        public string TemplateName { get; set; }
        public string Purpose { get; set; }
        public string Addressee { get; set; }
        public string WfCode { get; set; }
        public string WfStatus { get; set; }
        public int CurrentStepNo { get; set; }
        public string CurrentStepName { get; set; }
        public int? CurrentApproverEmpId { get; set; }
        public string CurrentApproverName { get; set; }
        public bool IsWorkTaskDone { get; set; }
        public DateTime CrtDateTime { get; set; }
        public DateTime? CompletedDateTime { get; set; }
    }

    public class HRLetterDetailsViewModel
    {
        public HRLetterRequest Request { get; set; }
        public EmployeeLetterProfileDto Employee { get; set; }
        public string CurrentApproverName { get; set; }
        public string HrAssistantName { get; set; }
        public string RenderedLetterText { get; set; }
        public List<HRLetterWfHistory> History { get; set; } = new();
        public List<HRLetterWorkflowStepViewModel> WorkflowSteps { get; set; } = new();
        public bool CanApprove { get; set; }
        public bool CanCompleteWorkTask { get; set; }
        public bool CanDownloadLetter { get; set; }
        public bool IsAdmin { get; set; }
        public bool CanAdminAct { get; set; }
    }

    public class HRLetterAdminBehalfRequest
    {
        public int RequestId { get; set; }
        public string ApproverName { get; set; }
        public string Remarks { get; set; }
    }

    public class HRLetterAdminReminderRequest
    {
        public int RequestId { get; set; }
    }

    public class HRLetterWorkflowStepViewModel
    {
        public int StepNo { get; set; }
        public string StepName { get; set; }
        public int? ApproverEmpId { get; set; }
        public string ApproverName { get; set; }
        public string Status { get; set; } // Completed, Current, Upcoming, Rejected
        public bool IsWorkTask { get; set; }
    }
}
