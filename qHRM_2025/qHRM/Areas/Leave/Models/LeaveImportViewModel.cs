using System;
using System.Collections.Generic;

namespace qHRM.Areas.Leave.Models
{
    public class LeaveImportResultViewModel
    {
        public bool Success { get; set; }
        public string ErrorMessage { get; set; }
        public string FileName { get; set; }
        public DateTime ImportedAt { get; set; } = DateTime.Now;
        public bool OverwriteExisting { get; set; }

        public int TotalRows { get; set; }
        public int ImportedCount { get; set; }
        public int UpdatedCount { get; set; }
        public int SkippedCount { get; set; }
        public int FailedCount { get; set; }
        public int BalancesUpdatedCount { get; set; }
        public int LedgerTxnsAddedCount { get; set; }

        public List<LeaveImportRowResult> Rows { get; set; } = new List<LeaveImportRowResult>();
    }

    public class LeaveImportRowResult
    {
        public int RowNumber { get; set; }
        public string ZohoId { get; set; }
        public string EmpId { get; set; }
        public string EmployeeName { get; set; }
        public string LeaveType { get; set; }
        public string FromDate { get; set; }
        public string ToDate { get; set; }
        public int Days { get; set; }
        public string ExcelStatus { get; set; }
        /// <summary>
        /// Imported | Updated | Skipped | Failed
        /// </summary>
        public string ActionStatus { get; set; }
        public int? LvId { get; set; }
        public string Details { get; set; }
    }
}
