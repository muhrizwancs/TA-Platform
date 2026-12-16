using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using TalentAcquisition.Application;
using TalentAcquisition.Core;
using TalentAcquisition.Web.Models;

namespace TalentAcquisition.Web.Controllers;

/// <summary>Step 12 (HR issues the offer letter) and step 13 (candidate accepts and becomes an employee).</summary>
public sealed class OffersController(
    IApplicationService applications,
    IHiringWorkflowService workflow,
    SignInManager<ApplicationUser> signInManager,
    UserManager<ApplicationUser> users) : AppController(users)
{
    private const string HrRoles = AppRoles.SuperAdmin + "," + AppRoles.HrDepartment;

    [Authorize(Roles = HrRoles)]
    [HttpGet]
    public async Task<IActionResult> Issue(Guid id)
    {
        var application = await applications.GetAsync(id, null, Ct);
        if (application is null) return NotFound();
        if (application.Status != ApplicationStatus.HrProcessing)
        {
            FlashError("An offer can only be issued while the application is with HR.");
            return RedirectToAction("Details", "Applications", new { id });
        }
        return View(new OfferForm { ApplicationId = id, CandidateName = application.Candidate.DisplayName, PositionTitle = application.JobOpening.Title });
    }

    [Authorize(Roles = HrRoles)]
    [HttpPost]
    public async Task<IActionResult> Issue(OfferForm form)
    {
        if (!ModelState.IsValid) return View(form);
        try
        {
            await workflow.IssueOfferAsync(form.ApplicationId, CurrentUserId,
                new OfferDraft(form.PositionTitle, form.StartDate, form.Compensation, form.AdditionalTerms, form.ValidDays), Ct);
            Flash("Offer letter issued. The candidate has been notified.");
            return RedirectToAction("Details", "Applications", new { id = form.ApplicationId });
        }
        catch (InvalidOperationException ex)
        {
            ModelState.AddModelError(string.Empty, ex.Message);
            return View(form);
        }
        catch (KeyNotFoundException) { return NotFound(); }
    }

    /// <summary>Printable offer letter. Visible to the candidate it belongs to and to authorized staff.</summary>
    [Authorize]
    [HttpGet]
    public async Task<IActionResult> Letter(Guid id)
    {
        var isStaff = AppRoles.Staff.Split(',').Any(User.IsInRole);
        var application = await applications.GetAsync(id, isStaff ? null : CurrentUserId, Ct);
        if (application?.Offer is null) return NotFound();
        if (isStaff && !await CanViewAsync(application)) return Forbid();
        return View(application);
    }

    [Authorize(Roles = AppRoles.Candidate)]
    [HttpPost]
    public async Task<IActionResult> Respond(Guid id, bool accept)
    {
        try
        {
            await workflow.RespondToOfferAsync(id, CurrentUserId, accept, Ct);
            if (accept)
            {
                var user = await UserManager.GetUserAsync(User);
                if (user is not null && !await UserManager.IsInRoleAsync(user, AppRoles.Employee))
                {
                    await UserManager.AddToRoleAsync(user, AppRoles.Employee);
                    await signInManager.RefreshSignInAsync(user);   // pick up the new role immediately
                }
                Flash("Congratulations and welcome aboard! Continue your onboarding in the learning portal.");
                return RedirectToAction("Index", "Learning");
            }
            Flash("You declined the offer. Thank you for your time.");
        }
        catch (InvalidOperationException ex) { FlashError(ex.Message); }
        catch (KeyNotFoundException) { return NotFound(); }
        return RedirectToAction("Track", "Applications", new { id });
    }
}
