using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using qHRM.Extensions.Alerts;
using qHRM.Areas.Employee.Models;
using qHRM.Areas.SysAdmin.Data;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Authorization;
using qHRM.Areas.Entity.Data;
using qHRM.Areas.Employee.Data;
using qHRM.Data;
using qHRM.Areas.General.Data;
using qHRM.Areas.Leave.Data;
using qHRM.Models;
using Syncfusion.XlsIO;

namespace QCSEF.Controllers
{
    [Area("Employee")]
    [Authorize]
    public class HrEmpGenInfoController : Controller
    {
        private readonly EmployeeContext _employeeContext;
        private readonly OrganizationContext _organizationContext;
        private readonly SysSelectListContext _sysSelectListContext;
        private readonly EntityContext _entityContext;
        private readonly LeaveContext _leaveContext;
        private readonly DbCommitContext<HrEmpGenInfo> _dbCommitContext;
        private readonly AdmUserGrpPrvContext _prvContext;
        private readonly qHRMasterContext _hrmContext;

        
        public HrEmpGenInfoController(EmployeeContext employeeContext,
                                      SysSelectListContext sysSelectListContext,
                                      OrganizationContext organizationContext,
                                      EntityContext entityContext,
                                      LeaveContext leaveContext,
                                      DbCommitContext<HrEmpGenInfo> dbCommitContext,
                                      AdmUserGrpPrvContext prvContext,
                                      qHRMasterContext hrmContext)
        {
            this._sysSelectListContext = sysSelectListContext;
            this._organizationContext = organizationContext;
            this._entityContext = entityContext;
            this._leaveContext = leaveContext;
            this._employeeContext = employeeContext;
            this._dbCommitContext = dbCommitContext;
            this._prvContext = prvContext;
            this._hrmContext = hrmContext;

        }

        // GET: HrEmpGenInfo
        public ActionResult Index()
        {
            try
            {
                //No Access Granted               
               if (HttpContext.Session.GetString("EM_GEN_INF") == null) return RedirectToPage("/Account/Login", new { area = "Identity" });
                int usrId = Convert.ToInt32(HttpContext.Session.GetInt32("userID"));
                int empSysId = Convert.ToInt32(HttpContext.Session.GetInt32("userEmpSysId"));
                int grpId = Convert.ToInt32(HttpContext.Session.GetInt32("userGrpId"));

                bool isSelfOnlyUser = _employeeContext.IsRestrictedSelfOnlyUser(empSysId, grpId);
                bool isOutsourceAdmin = !isSelfOnlyUser && _employeeContext.IsOutsourceAdmin(empSysId, grpId);

                //Start | Usr Prv//
                var objprv = _prvContext.Get("_user_priv_group", grpId).Where(x=>x.PrvCode == "EM_GEN_INF").FirstOrDefault();
                ViewBag.RecAdd = !isSelfOnlyUser && (objprv?.RecAdd ?? false);
                ViewBag.RecEdit = objprv?.RecEdit ?? false;
                ViewBag.RecDelete = !isSelfOnlyUser && (objprv?.RecDelete ?? false);
                ViewBag.CurrentEmpSysId = empSysId;
                //End | Usr Prv//

                if (isSelfOnlyUser)
                {
                    var selfData = _employeeContext.GetEmpView("SELF", empSysId, usrId);
                    ViewBag.DataSource = empSysId > 0 ? selfData.Where(x => x.EmpSysId == empSysId).ToList() : selfData;
                }
                else if (isOutsourceAdmin)
                {
                    ViewBag.DataSource = _employeeContext.GetEmpView("OUTSOURCE", empSysId > 0 ? empSysId : 97, usrId);
                }
                else
                {
                    ViewBag.DataSource = _employeeContext.GetEmpView("ALL", 0, usrId);
                }
                ViewBag.lstWrkType = _organizationContext.GetAllWrkTypeViews();
                return View();
                
            }
            catch (Exception ex)
            {
                throw ex;
            }

        }

        // GET: HrEmpGenInfo/CreateGet
        [HttpGet]
        public IActionResult HrEmpGenInfo_CreateNew(HrEmpGenInfo genInfo)
        {
            try
            {                
                int empSysId = Convert.ToInt32(HttpContext.Session.GetInt32("userEmpSysId"));
                int grpId = Convert.ToInt32(HttpContext.Session.GetInt32("userGrpId"));
                if (_employeeContext.IsRestrictedSelfOnlyUser(empSysId, grpId))
                {
                    return RedirectToAction(nameof(Index)).WithWarning("Employee", "Access denied. You cannot create new employee records.");
                }

                ViewBag.lstTitle = _sysSelectListContext.GetElements(SysSelectListContext.SelectListTypeEnum.TITL);
                ViewBag.lstEmpTyp = _sysSelectListContext.GetElements(SysSelectListContext.SelectListTypeEnum.EMP_TYP);
                ViewBag.lstPmtTyp = _sysSelectListContext.GetElements(SysSelectListContext.SelectListTypeEnum.PMT_TYP); 
                ViewBag.lstGender = _sysSelectListContext.GetElements(SysSelectListContext.SelectListTypeEnum.GND);  
                ViewBag.lstMrtlStat = _sysSelectListContext.GetElements(SysSelectListContext.SelectListTypeEnum.MRTL_STAT);  
                ViewBag.lstBldGrp = _sysSelectListContext.GetElements(SysSelectListContext.SelectListTypeEnum.BLD_GRP); 
                ViewBag.lstCurrStat = _sysSelectListContext.GetElements(SysSelectListContext.SelectListTypeEnum.EMP_CUR_STAT);
                ViewBag.lstTcktTyp = _sysSelectListContext.GetElements(SysSelectListContext.SelectListTypeEnum.TCKT_ALGB);
                ViewBag.lstCntry = _organizationContext.GetAllCntryViews();
                ViewBag.lstNlty = _organizationContext.GetAllNationalityViews();
                ViewBag.lstReligion = _organizationContext.GetAllReligionViews();
                ViewBag.lstWrkType = _organizationContext.GetAllWrkTypeViews();
                ViewBag.lstGrd = _employeeContext.GetFilteredGrades();
                ViewBag.lstGrp = _employeeContext.GetFilteredEmpGroups();
                ViewBag.lstLoc = _entityContext.GetAllLocsToAsgn();

                //Start | Usr Prv//
                var objprv = _prvContext.Get("_user_priv_group", grpId).Where(x => x.PrvCode == "EM_GEN_INF").FirstOrDefault();

                genInfo.JoinedDate = DateTime.Today;
                genInfo.PmtExpDate = DateTime.Today;
                genInfo.Dob = Convert.ToDateTime("2000-01-01");
                genInfo.CntryId = 1;
                genInfo.NltyId = 1;
                genInfo.WrktypId = 1;

                ViewBag.RecAdd = objprv?.RecAdd ?? false;
                //End | Usr Prv//

                return View("HrEmpGenInfo_Create", genInfo);
            }
            catch (Exception ex)
            {
                return RedirectToAction(nameof(Index)).WithWarning("Emp Info.", ex.Message);
            }

        }

        // POST: HrEmpGenInfo/Create
        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult HrEmpGenInfo_Create(HrEmpGenInfo genInfo)
        {
            int _result;
            try
            {
                if (genInfo.WrktypId == null || genInfo.WrktypId == 0)
                    genInfo.WrktypId = 1;
                if (genInfo.NameArb == null)
                    genInfo.NameArb = genInfo.PstName;
                if (genInfo.PmtExpDate == null)
                    genInfo.PmtExpDate = Convert.ToDateTime("01/01/1900");
                if (genInfo.PstExpDate == null)
                    genInfo.PstExpDate = Convert.ToDateTime("01/01/1900");
                if (genInfo.DrvLcnExpDate == null)
                    genInfo.DrvLcnExpDate = Convert.ToDateTime("01/01/1900");
                if (genInfo.HlthCrdExpDate == null)
                    genInfo.HlthCrdExpDate = Convert.ToDateTime("01/01/1900");

                genInfo.SrtOrd = _employeeContext.GetNextSrtOrdForNewEmployee();

                genInfo.AdId = genInfo.EmpId;
                genInfo.Password = genInfo.EmpId;
                _result = _dbCommitContext.commitChanges(LogEventTypes.INS, genInfo, (int)HttpContext.Session.GetInt32("userEmpSysId"));
                if (_result == 1)
                    return RedirectToAction(nameof(Index)).WithSuccess("Emp Info.", "Record Added Successfully");
                else
                    return View("HrEmpGenInfo_Create", genInfo);
            }
            catch (Exception)
            {
                return View("HrEmpGenInfo_Create", genInfo);
            }
        }

        // GET: HrEmpGenInfo/EditGet/5
        public IActionResult HrEmpGenInfo_EditGet(int id)
        {           
            try
            {
                int empSysId = Convert.ToInt32(HttpContext.Session.GetInt32("userEmpSysId"));
                int grpId = Convert.ToInt32(HttpContext.Session.GetInt32("userGrpId"));
                if (_employeeContext.IsRestrictedSelfOnlyUser(empSysId, grpId) && id != empSysId)
                {
                    return RedirectToAction(nameof(Index)).WithWarning("Employee", "Access denied. You can only view your own employee details.");
                }

                //var objResult = _employeeContext.GetEmpGenInfoView("_all", 0, HttpContext.Session.GetInt32("userEmpSysId")).Where(x => x.Emp_Sys_Id == id).FirstOrDefault();
                var objResult = _employeeContext.GetEmpGenInfoByEmpSysId(id);
                if (objResult == null)
                {
                    return RedirectToAction(nameof(Index)).WithDanger("Employee", "Employee record not found");
                }
                objResult.ex_EmpId = objResult.EmpId;
                objResult.ex_PmtId = objResult.PmtId;

                //Start | Usr Prv//
                var objprv = _prvContext.Get("_user_priv_group", grpId).Where(x => x.PrvCode == "EM_GEN_INF").FirstOrDefault();
                bool hasFullEdit = objprv?.RecEdit ?? false;
                bool isSelfProfile = (empSysId > 0 && id == empSysId);
                ViewBag.RecEdit = hasFullEdit;
                ViewBag.IsSelfLimitedEdit = !hasFullEdit && isSelfProfile;
                //End | Usr Prv//

                HttpContext.Session.SetInt32("EmpSysId", objResult.EmpSysId);
                HttpContext.Session.SetString("EmpName", objResult.FullName ?? "");
                ViewBag.lstTitle = _sysSelectListContext.GetElements(SysSelectListContext.SelectListTypeEnum.TITL);
                ViewBag.lstEmpTyp = _sysSelectListContext.GetElements(SysSelectListContext.SelectListTypeEnum.EMP_TYP);
                ViewBag.lstPmtTyp = _sysSelectListContext.GetElements(SysSelectListContext.SelectListTypeEnum.PMT_TYP);
                ViewBag.lstGender = _sysSelectListContext.GetElements(SysSelectListContext.SelectListTypeEnum.GND);
                ViewBag.lstMrtlStat = _sysSelectListContext.GetElements(SysSelectListContext.SelectListTypeEnum.MRTL_STAT);
                ViewBag.lstBldGrp = _sysSelectListContext.GetElements(SysSelectListContext.SelectListTypeEnum.BLD_GRP);
                ViewBag.lstCurrStat = _sysSelectListContext.GetElements(SysSelectListContext.SelectListTypeEnum.EMP_CUR_STAT);
                ViewBag.lstTcktTyp = _sysSelectListContext.GetElements(SysSelectListContext.SelectListTypeEnum.TCKT_ALGB);
                ViewBag.lstCntry = _organizationContext.GetAllCntryViews();
                ViewBag.lstNlty = _organizationContext.GetAllNationalityViews();
                ViewBag.lstReligion = _organizationContext.GetAllReligionViews();
                ViewBag.lstWrkType = _organizationContext.GetAllWrkTypeViews();
                ViewBag.lstGrd = _employeeContext.GetFilteredGrades();
                ViewBag.lstGrp = _employeeContext.GetFilteredEmpGroups();
                ViewBag.lstLoc = _entityContext.GetFilteredLocations();
                return View("HrEmpGenInfo_Edit", objResult);
            }
            catch (Exception ex)
            {
                return RedirectToAction(nameof(Index)).WithDanger("Employee", "Error loading employee details: " + ex.Message);
            }
        }

        // POST: HrEmpGenInfo/Edit/5
        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult HrEmpGenInfo_Edit(HrEmpGenInfo genInfo, bool SkipQidValidation = false)
        {
            int _result;
            try
            {
                ViewBag.SkipQidValidation = SkipQidValidation;

                if (SkipQidValidation)
                {
                    string[] qidFields = new[]
                    {
                        nameof(HrEmpGenInfo.PmtTyp),
                        nameof(HrEmpGenInfo.PmtId),
                        nameof(HrEmpGenInfo.PmtExpDate),
                        nameof(HrEmpGenInfo.PstNo),
                        nameof(HrEmpGenInfo.PstExpDate),
                        nameof(HrEmpGenInfo.PstCntryId),
                        nameof(HrEmpGenInfo.DrvLcnNo),
                        nameof(HrEmpGenInfo.DrvLcnExpDate),
                        nameof(HrEmpGenInfo.HlthCrdNo),
                        nameof(HrEmpGenInfo.HlthCrdExpDate)
                    };
                    foreach (var field in qidFields)
                    {
                        ModelState.Remove(field);
                    }

                    // Preserve existing DB values if any required QID/Visa field was left blank when skipping validation
                    var existing = _hrmContext.HrEmpGenInfo.AsNoTracking().FirstOrDefault(e => e.EmpSysId == genInfo.EmpSysId);
                    if (existing != null)
                    {
                        if (string.IsNullOrWhiteSpace(genInfo.PmtTyp)) genInfo.PmtTyp = existing.PmtTyp;
                        if (string.IsNullOrWhiteSpace(genInfo.PmtId)) genInfo.PmtId = existing.PmtId;
                        if (genInfo.PmtExpDate == default(DateTime)) genInfo.PmtExpDate = existing.PmtExpDate;
                    }
                }

                if (ModelState.IsValid)
                {
                    try
                    {
                        if (genInfo.NameArb == null)
                            genInfo.NameArb = genInfo.FullName;
                        if (genInfo.PmtExpDate == null)
                            genInfo.PmtExpDate = Convert.ToDateTime("01/01/1900");
                        if (genInfo.PstExpDate == null)
                            genInfo.PstExpDate = Convert.ToDateTime("01/01/1900");
                        if (genInfo.DrvLcnExpDate == null)
                            genInfo.DrvLcnExpDate = Convert.ToDateTime("01/01/1900");
                        if (genInfo.HlthCrdExpDate == null)
                            genInfo.HlthCrdExpDate = Convert.ToDateTime("01/01/1900");
                        if (genInfo.CurrStat == 0)
                            genInfo.SrvEndDate = null;
                        _result = _dbCommitContext.commitChanges(LogEventTypes.UPD, genInfo, (int)HttpContext.Session.GetInt32("userEmpSysId"));
                        if (_result == 1)
                            return RedirectToAction(nameof(Index)).WithSuccess("Emp Info.", "Record Updated Successfully");
                        else
                            return View("HrEmpGenInfo_Edit", genInfo);
                    }
                    catch (Exception)
                    {
                        return View("HrEmpGenInfo_Edit", genInfo);
                    }
                }
                else
                {
                    return View("HrEmpGenInfo_Edit", genInfo);
                }
            }
            catch
            {
                return View();
            }
        }

        // GET: HrEmpGenInfo/Deactivate/5
        public IActionResult HrEmpGenInfo_DeleteGet(int id)
        {
            try
            {
                int empSysId = Convert.ToInt32(HttpContext.Session.GetInt32("userEmpSysId"));
                int grpId = Convert.ToInt32(HttpContext.Session.GetInt32("userGrpId"));
                if (_employeeContext.IsRestrictedSelfOnlyUser(empSysId, grpId))
                {
                    return Content("<div class='alert alert-warning m-2'>Access denied.</div>");
                }

                //Start | Usr Prv//
                var objprv = _prvContext.Get("_user_priv_group", grpId).Where(x => x.PrvCode == "EM_GEN_INF").FirstOrDefault();
                ViewBag.RecDelete = objprv?.RecDelete ?? false;
                //End | Usr Prv//

                var oUsrGrp = _employeeContext.GetEmpGenInfoByEmpSysId(id);
                if (oUsrGrp == null)
                {
                    return Content("<div class='alert alert-danger m-2'>Employee record not found.</div>");
                }
                return PartialView("_HrEmpGenInfo_Delete", oUsrGrp);
            }
            catch (Exception ex)
            {
                return Content("<div class='alert alert-danger m-2'>Error loading employee: " + ex.Message + "</div>");
            }
        }

        // POST: HrEmpGenInfo/Deactivate/5 (Status change only: CurrStat -> 0 Inactive)
        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult HrEmpGenInfo_Delete(HrEmpGenInfo genInfo)
        {
            try
            {
                int userEmpSysId = Convert.ToInt32(HttpContext.Session.GetInt32("userEmpSysId"));
                int grpId = Convert.ToInt32(HttpContext.Session.GetInt32("userGrpId"));
                var objprv = _prvContext.Get("_user_priv_group", grpId).Where(x => x.PrvCode == "EM_GEN_INF").FirstOrDefault();
                if (objprv == null || !objprv.RecDelete)
                {
                    return RedirectToAction(nameof(Index)).WithWarning("Employee", "Access Denied: You do not have permission to deactivate employees.");
                }

                var existing = _employeeContext.GetEmpGenInfoByEmpSysId(genInfo.EmpSysId);
                if (existing == null)
                {
                    return RedirectToAction(nameof(Index)).WithWarning("Employee", "Employee record not found.");
                }

                if (existing.CurrStat == 0)
                {
                    return RedirectToAction(nameof(Index)).WithWarning("Employee", $"Employee {existing.FullName} ({existing.EmpId}) is already deactivated.");
                }

                existing.CurrStat = 0; // Status change to Inactive / Deactivated (no hard delete)
                _dbCommitContext.commitChanges(LogEventTypes.UPD, existing, userEmpSysId);

                return RedirectToAction(nameof(Index)).WithSuccess("Employee", $"Employee {existing.FullName} ({existing.EmpId}) deactivated successfully.");
            }
            catch (Exception ex)
            {
                return RedirectToAction(nameof(Index)).WithWarning("Emp Info", ex.Message);
            }
        }

        public IActionResult IsExistEmpID([Bind(Prefix = "EmpId")] string value, [Bind(Prefix = "ex_EmpId")] string exvalue)
        {
            if (exvalue != null)
            {
                if (value != exvalue)
                {
                    //var _itemfound = _employeeContext.GetView("_all", 0, HttpContext.Session.GetInt32("userEmpSysId")).Where(x => x.Emp_Id.ToLower() == value.ToLower()).FirstOrDefault();
                    var _itemfound = _employeeContext.GetAllEmpGenInfo().Where(x => x.EmpId.ToLower() == value.ToLower()).FirstOrDefault();
                    if (_itemfound != null)
                        return Json(data: false);
                    else
                        return Json(data: true);
                }
            }
            else
            {
                //var _itemfound = _employeeContext.GetView("_all", 0, HttpContext.Session.GetInt32("userEmpSysId")).Where(x => x.Emp_Id.ToLower() == value.ToLower()).FirstOrDefault();
                var _itemfound = _employeeContext.GetAllEmpGenInfo().Where(x => x.EmpId.ToLower() == value.ToLower()).FirstOrDefault();
                if (_itemfound != null)
                    return Json(data: false);
                else
                    return Json(data: true);

            }
            return Json(data: true);
        }

        public IActionResult IsExistQID([Bind(Prefix = "PmtId")] string value, [Bind(Prefix = "ex_PmtId")] string exvalue)
        {
            if (exvalue != null)
            {
                if (value != exvalue)
                {
                    //var _itemfound = _employeeContext.GetView("_all", 0, HttpContext.Session.GetInt32("userEmpSysId")).Where(x => x.Pmt_Id.ToLower() == value.ToLower()).FirstOrDefault();
                    var _itemfound = _employeeContext.GetAllEmpGenInfo().Where(x => x.PmtId.ToLower() == value.ToLower()).FirstOrDefault();
                    if (_itemfound != null)
                        return Json(data: false);
                    else
                        return Json(data: true);
                }
            }
            else
            {
                //var _itemfound = _employeeContext.GetView("_all", 0, HttpContext.Session.GetInt32("userEmpSysId")).Where(x => x.Pmt_Id.ToLower() == value.ToLower()).FirstOrDefault();
                var _itemfound = _employeeContext.GetAllEmpGenInfo().Where(x => x.PmtId.ToLower() == value.ToLower()).FirstOrDefault();
                if (_itemfound != null)
                    return Json(data: false);
                else
                    return Json(data: true);

            }
            return Json(data: true);
        }

        public IActionResult ValidateDOB([Bind(Prefix = "Dob")] DateTime? dob)
        {
            if (dob >= Convert.ToDateTime("01/01/1950") && dob <= DateTime.Now.AddYears(-10))
            {
                return Json(true);
            }
            return Json(false);
        }

        public IActionResult ValidateJoinedDate([Bind(Prefix = "JoinedDate")] DateTime? joinDate)
        {
            if (joinDate >= Convert.ToDateTime("01/01/1950") && joinDate <= DateTime.Now)
            {
                return Json(true);
            }
            return Json(false);
        }

        public IActionResult ValidatePmtExpDate([Bind(Prefix = "PmtExpDate")] DateTime? pmtExpDate)
        {
            if (pmtExpDate >= DateTime.Now.AddMonths(-3))
            {
                return Json(true);
            }
            return Json(false);
        }

        public IActionResult ValidateSvcEndDateDate([Bind(Prefix = "SrvEndDate")] DateTime? srvEndDate)
        {
            if (srvEndDate >= DateTime.Now.AddMonths(-1))
            {
                return Json(true);
            }
            return Json(false);
        }

        public IActionResult ValidateCntryId([Bind(Prefix = "CntryId")] int cntryId)
        {
            if (cntryId > 0)
            {
                return Json(true);
            }
            return Json(false);
        }

        public IActionResult ValidateNltyId([Bind(Prefix = "NltyId")] int nltyId)
        {
            if (nltyId > 0)
            {
                return Json(true);
            }
            return Json(false);
        }

        // POST: Self-Service update of ONLY Address Details & Emergency Contact Details for logged-in user
        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult HrEmpGenInfo_SelfEdit(HrEmpGenInfo posted)
        {
            try
            {
                int sessionEmpSysId = HttpContext.Session.GetInt32("userEmpSysId") ?? 0;
                if (sessionEmpSysId <= 0)
                {
                    return RedirectToPage("/Account/Login", new { area = "Identity" });
                }

                // Strictly self-only: always load the logged-in user's own employee record
                var existing = _hrmContext.HrEmpGenInfo.FirstOrDefault(e => e.EmpSysId == sessionEmpSysId);
                if (existing == null)
                {
                    return RedirectToAction(nameof(Index)).WithDanger("Employee", "Employee record not found.");
                }

                // Whitelist ONLY Address Details fields
                existing.PmtAddr = posted.PmtAddr;
                existing.BldNo = posted.BldNo;
                existing.SrtName = posted.SrtName;
                existing.Regoin = posted.Regoin;
                existing.PstlCode = posted.PstlCode;
                existing.City = posted.City;
                existing.AddrCntryId = posted.AddrCntryId;
                existing.HmPhone = posted.HmPhone;
                existing.MblPhone = posted.MblPhone;
                existing.PsnEmail = posted.PsnEmail;

                // Whitelist ONLY Emergency Contact Details fields
                existing.EmgCntRelation = posted.EmgCntRelation;
                existing.EmgCnt1 = posted.EmgCnt1;
                existing.EmgCnt2 = posted.EmgCnt2;
                existing.EmgCnt3 = posted.EmgCnt3;
                existing.EmgCntEmail = posted.EmgCntEmail;
                existing.Note = posted.Note;

                _hrmContext.SaveChanges();

                return RedirectToAction(nameof(HrEmpGenInfo_EditGet), new { id = sessionEmpSysId })
                    .WithSuccess("Employee Information", "Your Address Details and Emergency Contact Details have been updated successfully.");
            }
            catch (Exception ex)
            {
                int sessionEmpSysId = HttpContext.Session.GetInt32("userEmpSysId") ?? 0;
                return RedirectToAction(nameof(HrEmpGenInfo_EditGet), new { id = sessionEmpSysId })
                    .WithDanger("Employee Information", "Error updating details: " + ex.Message);
            }
        }

        // GET: Export all visible employees with full Personal, Official, Address, QID/Visa, Emergency Contact & Bank Account details to single Excel
        [HttpGet]
        public IActionResult ExportFullEmployeeExcel()
        {
            if (HttpContext.Session.GetString("EM_GEN_INF") == null)
                return RedirectToPage("/Account/Login", new { area = "Identity" });

            int usrId = Convert.ToInt32(HttpContext.Session.GetInt32("userID"));
            int empSysId = Convert.ToInt32(HttpContext.Session.GetInt32("userEmpSysId"));
            int grpId = Convert.ToInt32(HttpContext.Session.GetInt32("userGrpId"));

            bool isSelfOnlyUser = _employeeContext.IsRestrictedSelfOnlyUser(empSysId, grpId);
            bool isOutsourceAdmin = !isSelfOnlyUser && _employeeContext.IsOutsourceAdmin(empSysId, grpId);

            // Resolve visible EmpSysIds matching Index() scope
            var visibleList = (isSelfOnlyUser
                ? (empSysId > 0 ? _employeeContext.GetEmpView("SELF", empSysId, usrId).Where(x => x.EmpSysId == empSysId).ToList() : _employeeContext.GetEmpView("SELF", empSysId, usrId).ToList())
                : (isOutsourceAdmin
                    ? _employeeContext.GetEmpView("OUTSOURCE", empSysId > 0 ? empSysId : 97, usrId).ToList()
                    : _employeeContext.GetEmpView("ALL", 0, usrId).ToList()));

            var visibleIds = visibleList.Select(v => v.EmpSysId).Distinct().ToHashSet();
            var viewById = visibleList.GroupBy(v => v.EmpSysId).ToDictionary(g => g.Key, g => g.First());

            var employees = _hrmContext.HrEmpGenInfo
                .AsNoTracking()
                .Where(e => visibleIds.Contains(e.EmpSysId))
                .OrderBy(e => e.EmpId)
                .ToList();

            // Lookup dictionaries
            var cntryMap = _organizationContext.GetAllCntryViews()?.GroupBy(x => x.CntryId).ToDictionary(g => g.Key, g => g.First().CntryNameEng) ?? new Dictionary<int, string>();
            var nltyMap = _organizationContext.GetAllNationalityViews()?.GroupBy(x => x.NltyId).ToDictionary(g => g.Key, g => g.First().NltyNameEng) ?? new Dictionary<int, string>();
            var relMap = _organizationContext.GetAllReligionViews()?.GroupBy(x => x.RelId).ToDictionary(g => g.Key, g => g.First().RelNameEng) ?? new Dictionary<int, string>();
            var wrkTypMap = _organizationContext.GetAllWrkTypeViews()?.GroupBy(x => x.WrktypId).ToDictionary(g => g.Key, g => g.First().NameEng) ?? new Dictionary<int, string>();
            var locMap = _entityContext.GetFilteredLocations()?.GroupBy(x => x.LocId).ToDictionary(g => g.Key, g => g.First().NameEng) ?? new Dictionary<int, string>();
            var grdMap = _employeeContext.GetFilteredGrades()?.GroupBy(x => x.GrdId).ToDictionary(g => g.Key, g => g.First().TitleEng) ?? new Dictionary<int, string>();
            var grpMap = _employeeContext.GetFilteredEmpGroups()?.GroupBy(x => x.GrpId).ToDictionary(g => g.Key, g => g.First().TitleEng) ?? new Dictionary<int, string>();
            var currStatMap = _sysSelectListContext.GetElements(SysSelectListContext.SelectListTypeEnum.EMP_CUR_STAT)?
                .GroupBy(x => (int)x.Indx).ToDictionary(g => g.Key, g => g.First().ElmntTxt) ?? new Dictionary<int, string>();

            var bankByEmpId = _hrmContext.HrEmpBankAcct
                .AsNoTracking()
                .Where(b => visibleIds.Contains(b.EmpSysId) && b.RecStat == 1)
                .ToList()
                .GroupBy(b => b.EmpSysId)
                .ToDictionary(
                    g => g.Key,
                    g => g.OrderByDescending(b => b.SlryAcct).ThenByDescending(b => b.AcctId).First()
                );

            string FmtDate(DateTime? dt)
            {
                if (!dt.HasValue || dt.Value.Year <= 1901) return "";
                return dt.Value.ToString("dd/MM/yyyy");
            }
            string LookupInt(Dictionary<int, string> map, int? key) => (key.HasValue && map.TryGetValue(key.Value, out var v)) ? (v ?? "") : "";

            using var excelEngine = new ExcelEngine();
            IApplication app = excelEngine.Excel;
            app.DefaultVersion = ExcelVersion.Excel2016;
            IWorkbook workbook = app.Workbooks.Create(1);
            IWorksheet sheet = workbook.Worksheets[0];
            sheet.Name = "Employee Full Details";

            // Section Groups (Row 1)
            var sections = new (string Title, int StartCol, int EndCol, Syncfusion.Drawing.Color BgColor)[]
            {
                ("Personal Details",          1,  14, Syncfusion.Drawing.Color.FromArgb(84, 0, 51)),
                ("Official Details",          15, 27, Syncfusion.Drawing.Color.FromArgb(30, 58, 138)),
                ("Address Details",           28, 37, Syncfusion.Drawing.Color.FromArgb(20, 83, 45)),
                ("QID / Visa Details",        38, 47, Syncfusion.Drawing.Color.FromArgb(124, 45, 18)),
                ("Emergency Contact Details", 48, 53, Syncfusion.Drawing.Color.FromArgb(88, 28, 135)),
                ("Bank Account Details",      54, 62, Syncfusion.Drawing.Color.FromArgb(15, 118, 110))
            };

            foreach (var sec in sections)
            {
                var rng = sheet.Range[1, sec.StartCol, 1, sec.EndCol];
                rng.Merge();
                rng.Text = sec.Title;
                rng.CellStyle.Color = sec.BgColor;
                rng.CellStyle.Font.Color = ExcelKnownColors.White;
                rng.CellStyle.Font.Bold = true;
                rng.CellStyle.Font.Size = 11;
                rng.CellStyle.HorizontalAlignment = ExcelHAlign.HAlignCenter;
                rng.CellStyle.VerticalAlignment = ExcelVAlign.VAlignCenter;
            }
            sheet.Rows[0].RowHeight = 24;

            // Column Headers (Row 2)
            string[] headers = new[]
            {
                // Personal Details (1-14)
                "Emp ID", "Title", "First Name", "Middle Name", "Last Name", "Passport Name", "Arabic Name",
                "Date of Birth", "Gender", "Marital Status", "Blood Group", "Country", "Nationality", "Religion",
                // Official Details (15-27)
                "Joined Date", "Employment Status", "Service End Date", "Department", "Designation",
                "Office Location", "Employment Type", "Grade", "Employee Group", "Air Ticket Type",
                "Work Type", "Seating Location", "Overtime Enabled",
                // Address Details (28-37)
                "Permanent Address", "Building No", "Street Name", "Region", "Postal Code",
                "City", "Address Country", "Home Phone", "Mobile Phone", "Personal Email",
                // QID / Visa Details (38-47)
                "Permit Type", "QID / Visa No", "QID Expiry Date", "Passport No", "Passport Expiry Date",
                "Passport Country", "Driving License No", "Driving License Expiry", "Health Card No", "Health Card Expiry",
                // Emergency Contact Details (48-53)
                "Emergency Contact Relation", "Emergency Contact 1", "Emergency Contact 2", "Emergency Contact 3",
                "Emergency Contact Email", "Note",
                // Bank Account Details (54-62)
                "Bank Name", "Bank Short Name", "Branch Name", "Account Name", "Account Type",
                "Account Number", "IBAN", "Account Open Date", "Salary Account"
            };

            for (int c = 0; c < headers.Length; c++)
            {
                var cell = sheet[2, c + 1];
                cell.Text = headers[c];
                cell.CellStyle.Color = Syncfusion.Drawing.Color.FromArgb(241, 245, 249);
                cell.CellStyle.Font.Bold = true;
                cell.CellStyle.Font.Size = 10;
                cell.CellStyle.Borders[ExcelBordersIndex.EdgeBottom].LineStyle = ExcelLineStyle.Thin;
            }
            sheet.Rows[1].RowHeight = 22;

            // Data Rows (Row 3+)
            int rowIdx = 3;
            foreach (var e in employees)
            {
                viewById.TryGetValue(e.EmpSysId, out var vw);
                int col = 1;

                // Personal Details
                sheet[rowIdx, col++].Text = e.EmpId ?? "";
                sheet[rowIdx, col++].Text = e.Title ?? "";
                sheet[rowIdx, col++].Text = e.FirstName ?? "";
                sheet[rowIdx, col++].Text = e.MdlName ?? "";
                sheet[rowIdx, col++].Text = e.LastName ?? "";
                sheet[rowIdx, col++].Text = e.PstName ?? "";
                sheet[rowIdx, col++].Text = e.NameArb ?? "";
                sheet[rowIdx, col++].Text = FmtDate(e.Dob);
                sheet[rowIdx, col++].Text = e.Gender ?? "";
                sheet[rowIdx, col++].Text = e.MrtlStat ?? "";
                sheet[rowIdx, col++].Text = e.BldGrp ?? "";
                sheet[rowIdx, col++].Text = LookupInt(cntryMap, e.CntryId);
                sheet[rowIdx, col++].Text = LookupInt(nltyMap, e.NltyId);
                sheet[rowIdx, col++].Text = LookupInt(relMap, e.RelId);

                // Official Details
                sheet[rowIdx, col++].Text = FmtDate(e.JoinedDate);
                sheet[rowIdx, col++].Text = !string.IsNullOrEmpty(vw?.CurStatTxt) ? vw.CurStatTxt : LookupInt(currStatMap, e.CurrStat);
                sheet[rowIdx, col++].Text = FmtDate(e.SrvEndDate);
                sheet[rowIdx, col++].Text = vw?.DeptName ?? "";
                sheet[rowIdx, col++].Text = vw?.DesigName ?? "";
                sheet[rowIdx, col++].Text = LookupInt(locMap, e.LocId);
                sheet[rowIdx, col++].Text = e.EmpType ?? "";
                sheet[rowIdx, col++].Text = LookupInt(grdMap, e.GrdId);
                sheet[rowIdx, col++].Text = LookupInt(grpMap, e.GrpId);
                sheet[rowIdx, col++].Text = e.TcktTyp ?? "";
                sheet[rowIdx, col++].Text = !string.IsNullOrEmpty(vw?.WrkTypName) ? vw.WrkTypName : LookupInt(wrkTypMap, e.WrktypId);
                sheet[rowIdx, col++].Text = e.SeatingLocation ?? "";
                sheet[rowIdx, col++].Text = e.OtEnabled ? "Yes" : "No";

                // Address Details
                sheet[rowIdx, col++].Text = e.PmtAddr ?? "";
                sheet[rowIdx, col++].Text = e.BldNo ?? "";
                sheet[rowIdx, col++].Text = e.SrtName ?? "";
                sheet[rowIdx, col++].Text = e.Regoin ?? "";
                sheet[rowIdx, col++].Text = e.PstlCode ?? "";
                sheet[rowIdx, col++].Text = e.City ?? "";
                sheet[rowIdx, col++].Text = LookupInt(cntryMap, e.AddrCntryId);
                sheet[rowIdx, col++].Text = e.HmPhone ?? "";
                sheet[rowIdx, col++].Text = e.MblPhone ?? "";
                sheet[rowIdx, col++].Text = e.PsnEmail ?? "";

                // QID / Visa Details
                sheet[rowIdx, col++].Text = e.PmtTyp ?? "";
                sheet[rowIdx, col++].Text = e.PmtId ?? "";
                sheet[rowIdx, col++].Text = FmtDate(e.PmtExpDate);
                sheet[rowIdx, col++].Text = e.PstNo ?? "";
                sheet[rowIdx, col++].Text = FmtDate(e.PstExpDate);
                sheet[rowIdx, col++].Text = LookupInt(cntryMap, e.PstCntryId);
                sheet[rowIdx, col++].Text = e.DrvLcnNo ?? "";
                sheet[rowIdx, col++].Text = FmtDate(e.DrvLcnExpDate);
                sheet[rowIdx, col++].Text = e.HlthCrdNo ?? "";
                sheet[rowIdx, col++].Text = FmtDate(e.HlthCrdExpDate);

                // Emergency Contact Details
                sheet[rowIdx, col++].Text = e.EmgCntRelation ?? "";
                sheet[rowIdx, col++].Text = e.EmgCnt1 ?? "";
                sheet[rowIdx, col++].Text = e.EmgCnt2 ?? "";
                sheet[rowIdx, col++].Text = e.EmgCnt3 ?? "";
                sheet[rowIdx, col++].Text = e.EmgCntEmail ?? "";
                sheet[rowIdx, col++].Text = e.Note ?? "";

                // Bank Account Details
                bankByEmpId.TryGetValue(e.EmpSysId, out var bank);
                sheet[rowIdx, col++].Text = bank?.BankName ?? "";
                sheet[rowIdx, col++].Text = bank?.ShtBankName ?? "";
                sheet[rowIdx, col++].Text = bank?.BranchName ?? "";
                sheet[rowIdx, col++].Text = bank?.AcctName ?? "";
                sheet[rowIdx, col++].Text = bank?.AcctType ?? "";
                sheet[rowIdx, col++].Text = bank?.AcctNo ?? "";
                sheet[rowIdx, col++].Text = bank?.Iban ?? "";
                sheet[rowIdx, col++].Text = FmtDate(bank?.OpndDate);
                sheet[rowIdx, col++].Text = bank != null ? (bank.SlryAcct ? "Yes" : "No") : "";

                rowIdx++;
            }

            sheet.UsedRange.AutofitColumns();
            sheet.Range[3, 1].FreezePanes();

            using var ms = new MemoryStream();
            workbook.SaveAs(ms);
            string fileName = $"Employees_Full_Details_{DateTime.Now:yyyyMMdd_HHmm}.xlsx";
            return File(ms.ToArray(), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", fileName);
        }
    }
}