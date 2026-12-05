using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace qHRM.Areas.HRLetters.Data
{
    public class HRLetterDbContext : DbContext
    {
        public HRLetterDbContext(DbContextOptions<HRLetterDbContext> options) : base(options) { }

        public DbSet<HRLetterTemplate> HRLetterTemplates { get; set; }
        public DbSet<HRLetterRequest> HRLetterRequests { get; set; }
        public DbSet<HRLetterWfHistory> HRLetterWfHistories { get; set; }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);

            modelBuilder.Entity<HRLetterRequest>()
                .HasOne(r => r.Template)
                .WithMany()
                .HasForeignKey(r => r.TemplateId);

            modelBuilder.Entity<HRLetterWfHistory>()
                .HasOne(h => h.Request)
                .WithMany(r => r.History)
                .HasForeignKey(h => h.RequestId)
                .OnDelete(DeleteBehavior.Cascade);
        }
    }

    [Table("HR_Letter_Template")]
    public class HRLetterTemplate
    {
        [Key]
        [Column("Template_Id")]
        public int TemplateId { get; set; }

        [Required]
        [StringLength(50)]
        [Column("Template_Code")]
        public string TemplateCode { get; set; }

        [Required]
        [StringLength(50)]
        [Column("Category")]
        public string Category { get; set; }

        [Required]
        [StringLength(200)]
        [Column("Template_Name")]
        public string TemplateName { get; set; }

        [Required]
        [StringLength(50)]
        [Column("Default_Wf_Code")]
        public string DefaultWfCode { get; set; }

        [StringLength(300)]
        [Column("Subject_Line")]
        public string SubjectLine { get; set; }

        [Required]
        [Column("Body_Content")]
        public string BodyContent { get; set; }

        [Required]
        [StringLength(150)]
        [Column("Signatory_Title")]
        public string SignatoryTitle { get; set; } = "Human Resource Manager";

        [Column("Docx_Blob")]
        public byte[] DocxBlob { get; set; }

        [Column("Is_Active")]
        public bool IsActive { get; set; } = true;

        [Column("Rec_Stat")]
        public short RecStat { get; set; } = 1;

        [Column("Crt_By")]
        public int? CrtBy { get; set; }

        [Column("Crt_DateTime")]
        public DateTime CrtDateTime { get; set; } = DateTime.Now;

        [Column("Mdf_By")]
        public int? MdfBy { get; set; }

        [Column("Mdf_DateTime")]
        public DateTime? MdfDateTime { get; set; }
    }

    [Table("HR_Letter_Request")]
    public class HRLetterRequest
    {
        [Key]
        [Column("Request_Id")]
        public int RequestId { get; set; }

        [Required]
        [StringLength(60)]
        [Column("Ref_No")]
        public string RefNo { get; set; }

        [Column("Emp_Sys_Id")]
        public int EmpSysId { get; set; }

        [Column("Template_Id")]
        public int TemplateId { get; set; }

        [Required]
        [StringLength(50)]
        [Column("Letter_Category")]
        public string LetterCategory { get; set; }

        [Required]
        [StringLength(150)]
        [Column("Purpose")]
        public string Purpose { get; set; }

        [StringLength(300)]
        [Column("Purpose_Other")]
        public string PurposeOther { get; set; }

        [StringLength(250)]
        [Column("Addressee")]
        public string Addressee { get; set; }

        [StringLength(200)]
        [Column("Bank_Name")]
        public string BankName { get; set; }

        [StringLength(300)]
        [Column("Bank_Address")]
        public string BankAddress { get; set; }

        [StringLength(100)]
        [Column("Account_Number")]
        public string AccountNumber { get; set; }

        [Column("Current_Salary", TypeName = "decimal(18,2)")]
        public decimal? CurrentSalary { get; set; }

        [Column("Loan_Amount", TypeName = "decimal(18,2)")]
        public decimal? LoanAmount { get; set; }

        [Column("Current_Loan_Balance", TypeName = "decimal(18,2)")]
        public decimal? CurrentLoanBalance { get; set; }

        [StringLength(150)]
        [Column("Settlement_Info")]
        public string SettlementInfo { get; set; }

        [StringLength(150)]
        [Column("Visa_Country")]
        public string VisaCountry { get; set; }

        [StringLength(150)]
        [Column("Visa_Type")]
        public string VisaType { get; set; }

        [StringLength(50)]
        [Column("Signature_Flow")]
        public string SignatureFlow { get; set; }

        [Column("Requires_Polo_Owwa")]
        public bool RequiresPoloOwwa { get; set; }

        [Column("Include_Salary")]
        public bool IncludeSalary { get; set; } = true;

        [StringLength(100)]
        [Column("Noc_Type")]
        public string NocType { get; set; }

        [Column("Travel_From_Date")]
        public DateTime? TravelFromDate { get; set; }

        [Column("Travel_To_Date")]
        public DateTime? TravelToDate { get; set; }

        [Column("Last_Working_Day")]
        public DateTime? LastWorkingDay { get; set; }

        [Column("Additional_Notes")]
        public string AdditionalNotes { get; set; }

        [Column("Fields_Json")]
        public string FieldsJson { get; set; }

        [Required]
        [StringLength(50)]
        [Column("Wf_Code")]
        public string WfCode { get; set; }

        [Required]
        [StringLength(50)]
        [Column("Wf_Status")]
        public string WfStatus { get; set; } = "Pending";

        [Column("Current_Step_No")]
        public int CurrentStepNo { get; set; } = 1;

        [StringLength(100)]
        [Column("Current_Step_Name")]
        public string CurrentStepName { get; set; }

        [Column("Current_Approver_Emp_Id")]
        public int? CurrentApproverEmpId { get; set; }

        [Column("Hr_Assistant_Emp_Id")]
        public int? HrAssistantEmpId { get; set; }

        [Column("Is_Work_Task_Done")]
        public bool IsWorkTaskDone { get; set; }

        [Column("Completed_DateTime")]
        public DateTime? CompletedDateTime { get; set; }

        [Column("Rec_Stat")]
        public short RecStat { get; set; } = 1;

        [Column("Crt_By")]
        public int? CrtBy { get; set; }

        [Column("Crt_DateTime")]
        public DateTime CrtDateTime { get; set; } = DateTime.Now;

        [Column("Mdf_By")]
        public int? MdfBy { get; set; }

        [Column("Mdf_DateTime")]
        public DateTime? MdfDateTime { get; set; }

        public virtual HRLetterTemplate Template { get; set; }
        public virtual ICollection<HRLetterWfHistory> History { get; set; } = new List<HRLetterWfHistory>();
    }

    [Table("HR_Letter_Wf_History")]
    public class HRLetterWfHistory
    {
        [Key]
        [Column("History_Id")]
        public int HistoryId { get; set; }

        [Column("Request_Id")]
        public int RequestId { get; set; }

        [Column("Step_No")]
        public int StepNo { get; set; }

        [Required]
        [StringLength(100)]
        [Column("Step_Name")]
        public string StepName { get; set; }

        [Column("Action_By_Emp_Id")]
        public int ActionByEmpId { get; set; }

        [StringLength(150)]
        [Column("Action_By_Name")]
        public string ActionByName { get; set; }

        [Required]
        [StringLength(50)]
        [Column("Action_Status")]
        public string ActionStatus { get; set; }

        [StringLength(1000)]
        [Column("Comments")]
        public string Comments { get; set; }

        [Column("Action_DateTime")]
        public DateTime ActionDateTime { get; set; } = DateTime.Now;

        public virtual HRLetterRequest Request { get; set; }
    }
}
