using System;
using System.Collections.Generic;

namespace qHRM.Areas.Attendance.Models
{
    public class AttendanceRegImportResultViewModel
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
        public int PendingCount { get; set; }
        public int ShiftsSyncedCount { get; set; }

        public List<AttendanceRegImportRowResult> Rows { get; set; } = new List<AttendanceRegImportRowResult>();
    }

    public class AttendanceRegImportRowResult
    {
        public int RowNumber { get; set; }
        public string EmpId { get; set; }
        public string EmployeeName { get; set; }
        public string AttendanceDate { get; set; }
        public string ReqInTime { get; set; }
        public string ReqOutTime { get; set; }
        public string TotalHours { get; set; }
        public string ReasonCategory { get; set; }
        public string ExcelStatus { get; set; }
        public string MappedStatus { get; set; }
        public string ReqNo { get; set; }
        public int? AtnExpId { get; set; }
        /// <summary>
        /// Imported | Updated | Skipped | Failed
        /// </summary>
        public string ActionStatus { get; set; }
        public string Details { get; set; }
    }
}
