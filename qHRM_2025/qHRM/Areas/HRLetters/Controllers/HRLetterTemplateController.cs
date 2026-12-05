using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using qHRM.Areas.HRLetters.Data;
using qHRM.Extensions.Alerts;

namespace qHRM.Areas.HRLetters.Controllers
{
    [Area("HRLetters")]
    [Authorize]
    public class HRLetterTemplateController : Controller
    {
        private readonly HRLetterDbContext _db;

        public HRLetterTemplateController(HRLetterDbContext db)
        {
            _db = db;
        }

        private int CurrentEmpSysId => HttpContext.Session.GetInt32("userEmpSysId") ?? 0;
        private int CurrentGrpId => HttpContext.Session.GetInt32("userGrpId") ?? 0;
        private bool HasTemplatePrivilege =>
            HttpContext.Session.GetString("HRL_TPL") != null
            || CurrentGrpId == 1 || CurrentGrpId == 2 || CurrentGrpId == 3 || CurrentGrpId == 9;

        public async Task<IActionResult> Index()
        {
            if (!HasTemplatePrivilege)
                return RedirectToAction("Index", "HRLetter", new { area = "HRLetters" })
                    .WithWarning("Access Denied", "You do not have permission to manage HR Letter Templates.");

            var templates = await _db.HRLetterTemplates
                .Where(t => t.RecStat == 1)
                .OrderBy(t => t.TemplateId)
                .ToListAsync();

            return View(templates);
        }

        [HttpGet]
        public IActionResult Create()
        {
            if (!HasTemplatePrivilege) return Forbid();
            return View("Edit", new HRLetterTemplate
            {
                IsActive = true,
                DefaultWfCode = "HRL_STANDARD",
                SignatoryTitle = "Human Resource Manager"
            });
        }

        [HttpGet]
        public async Task<IActionResult> Edit(int id)
        {
            if (!HasTemplatePrivilege) return Forbid();
            var tpl = await _db.HRLetterTemplates.FirstOrDefaultAsync(t => t.TemplateId == id && t.RecStat == 1);
            if (tpl == null) return NotFound();
            return View(tpl);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Save(HRLetterTemplate model, IFormFile docxFile)
        {
            if (!HasTemplatePrivilege) return Forbid();

            if (!ModelState.IsValid)
                return View("Edit", model);

            byte[] uploadedBytes = null;
            if (docxFile != null && docxFile.Length > 0)
            {
                using var ms = new MemoryStream();
                await docxFile.CopyToAsync(ms);
                uploadedBytes = ms.ToArray();
            }

            if (model.TemplateId == 0)
            {
                model.DocxBlob = uploadedBytes;
                model.RecStat = 1;
                model.CrtBy = CurrentEmpSysId;
                model.CrtDateTime = DateTime.Now;
                _db.HRLetterTemplates.Add(model);
            }
            else
            {
                var existing = await _db.HRLetterTemplates.FirstOrDefaultAsync(t => t.TemplateId == model.TemplateId);
                if (existing == null) return NotFound();

                existing.TemplateCode = model.TemplateCode;
                existing.Category = model.Category;
                existing.TemplateName = model.TemplateName;
                existing.DefaultWfCode = model.DefaultWfCode;
                existing.SubjectLine = model.SubjectLine;
                existing.BodyContent = model.BodyContent;
                existing.SignatoryTitle = model.SignatoryTitle;
                existing.IsActive = model.IsActive;
                if (uploadedBytes != null) existing.DocxBlob = uploadedBytes;
                existing.MdfBy = CurrentEmpSysId;
                existing.MdfDateTime = DateTime.Now;
                _db.HRLetterTemplates.Update(existing);
            }

            await _db.SaveChangesAsync();
            return RedirectToAction(nameof(Index)).WithSuccess("Template Saved", $"Template '{model.TemplateName}' saved successfully.");
        }
    }
}
