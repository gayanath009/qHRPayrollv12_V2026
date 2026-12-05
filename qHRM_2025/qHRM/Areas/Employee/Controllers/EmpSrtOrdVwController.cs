using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using qHRM.Areas.Employee.Data;
using qHRM.Areas.Employee.Models;
using qHRM.Data;
using qHRM.Extensions.Alerts;
using System;
using System.Linq;

namespace qHRM.Areas.Employee.Controllers
{
    [Area("Employee")]
    //[Authorize]
    public class EmpSrtOrdVwController : Controller
    {
        private readonly EmployeeContext _employeeContext;
        private readonly DbCommitContext<HrEmpGenInfo> _dbCommitContext;

        public EmpSrtOrdVwController(EmployeeContext employeeContext, DbCommitContext<HrEmpGenInfo> dbCommitContext)
        {
            _employeeContext = employeeContext;
            _dbCommitContext = dbCommitContext;
        }
        public IActionResult Index()
        {
            try
            {
                int userGrpId = HttpContext.Session.GetInt32("userGrpId") ?? 0;
                var prv = HttpContext.Session.GetString("EM_SRT_ORD");
                if (userGrpId != 1 && userGrpId != 2 && prv == null)
                {
                    return RedirectToPage("/Account/AccessDenied", new { area = "Identity" });
                }

                int entId = HttpContext.Session.GetInt32("userEntId") ?? 1;
                ViewBag.EmpSrtOrdLst = _employeeContext.GetEmpSrtOdrVws(entId, 0).ToList();
                return View();
            }
            catch { throw; }
        }

        // GET: EmpSrtOrdVw/UpdateGet
        public ActionResult UpdateGet(int empSysId)
        {
            int userGrpId = HttpContext.Session.GetInt32("userGrpId") ?? 0;
            var prv = HttpContext.Session.GetString("EM_SRT_ORD");
            if (userGrpId != 1 && userGrpId != 2 && prv == null)
            {
                return Unauthorized();
            }

            int entId = HttpContext.Session.GetInt32("userEntId") ?? 1;
            var empSrtOrdVw = _employeeContext.GetEmpSrtOdrVws(entId, empSysId).FirstOrDefault();
            if (empSrtOrdVw == null) return NotFound();
            empSrtOrdVw.ex_EmpSrtOrd = empSrtOrdVw.EmpSrtOrd > 0
                ? empSrtOrdVw.EmpSrtOrd
                : (empSrtOrdVw.DeptSrtOrd * 100000 + 1);
            return PartialView("_EmpSrtOrdVw_Updt", empSrtOrdVw);
        }

        // POST: EmpSrtOrdVw/Update
        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult Update(EmpSrtOrdVw empSrtOrdVw)
        {
            try
            {
                int userGrpId = HttpContext.Session.GetInt32("userGrpId") ?? 0;
                var prv = HttpContext.Session.GetString("EM_SRT_ORD");
                if (userGrpId != 1 && userGrpId != 2 && prv == null)
                {
                    return Unauthorized();
                }

                if (empSrtOrdVw.ex_EmpSrtOrd <= 0)
                {
                    return RedirectToAction(nameof(Index)).WithWarning("Employee Sort Order", "Please enter a valid positive sort order");
                }

                var empGenInfo = _employeeContext.GetEmpGenInfoByEmpSysId(empSrtOrdVw.EmpSysId);
                if (empGenInfo == null)
                {
                    return RedirectToAction(nameof(Index)).WithWarning("Employee Sort Order", "Employee record not found");
                }

                const int deptMultiplier = 100000;
                int nwSrtOrd = empSrtOrdVw.ex_EmpSrtOrd >= deptMultiplier
                    ? empSrtOrdVw.ex_EmpSrtOrd
                    : (empSrtOrdVw.DeptSrtOrd * deptMultiplier + empSrtOrdVw.ex_EmpSrtOrd);

                if ((empGenInfo.SrtOrd ?? 0) != nwSrtOrd)
                {
                    empGenInfo.SrtOrd = nwSrtOrd;
                    int userEmpSysId = HttpContext.Session.GetInt32("userEmpSysId") ?? 0;
                    _dbCommitContext.commitChanges(LogEventTypes.UPD, empGenInfo, userEmpSysId);
                    _employeeContext.UpdateEmpSrtOrd(empSrtOrdVw.DeptId, nwSrtOrd, empSrtOrdVw.EmpSysId);
                    return RedirectToAction(nameof(Index)).WithSuccess("Employee Sort Order", "Record updated Successfully");
                }
                else
                    return RedirectToAction(nameof(Index)).WithSuccess("Employee Sort Order", "No changes found to update");
            }
            catch (Exception ex)
            {
                return RedirectToAction(nameof(Index)).WithWarning("Employee Sort Order", "Update Record failed: " + ex.Message);
            }
        }
    }
}
