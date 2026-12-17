using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.JsonPatch;
using Microsoft.AspNetCore.Mvc;
using Newtonsoft.Json;
using SFA.DAS.ApprenticeApp.Application;
using SFA.DAS.ApprenticeApp.Domain.Interfaces;
using SFA.DAS.ApprenticeApp.Domain.Models;
using SFA.DAS.ApprenticeApp.Pwa.Helpers;
using SFA.DAS.ApprenticeApp.Pwa.Models;
using SFA.DAS.ApprenticeApp.Pwa.Services;

namespace SFA.DAS.ApprenticeApp.Pwa.Controllers;

public class TermsController : Controller
{
    private readonly ILogger<TermsController> _logger;
    private readonly IOuterApiClient _client;
    private readonly ICommitmentsService _commitmentsService;
    private readonly IApprenticeContext _apprenticeContext;

    public TermsController
        (
        ILogger<TermsController> logger,
        IOuterApiClient client,
        ICommitmentsService commitmentsService,
        IApprenticeContext apprenticeContext
        )
    {
        _logger = logger;
        _client = client;
        _commitmentsService = commitmentsService;
        _apprenticeContext = apprenticeContext;
    }

    [Authorize]
    public async Task<IActionResult> Index()
    {        
        var apprenticeId = _apprenticeContext.ApprenticeId;

        if (!Guid.TryParse(apprenticeId, out var apprenticeGuid))
        {
            _logger.LogWarning("ApprenticeId claim is missing or invalid in Terms Index.");
            return RedirectToAction("Error", "Account");
        }

        // update apprentice log in time (feeds ApprenticeAppLogins via a trigger in the accounts DB).
        // Never let a failure here stop the apprentice getting into the app.
        try
        {
            await _client.UpdateApprentice(apprenticeGuid, new JsonPatchDocument<Apprentice>().Replace(x => x.AppLastLoggedIn, DateTime.UtcNow));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to update AppLastLoggedIn for apprentice {ApprenticeId}", apprenticeGuid);
        }

        if (!string.IsNullOrEmpty(apprenticeId))
        {
            var termsAccepted = Claims.GetClaim(HttpContext, Constants.TermsAcceptedClaimKey);

            if (termsAccepted != null && termsAccepted == "True")
            {
                var apprenticeDetails = await _client.GetApprenticeDetails(new Guid(apprenticeId));

                var nextStep = await _commitmentsService.HandleConfirmationStatus(apprenticeDetails, Guid.Parse(apprenticeId));
                if (!string.IsNullOrEmpty(nextStep.ConfirmModelJson))
                {
                    TempData["ConfirmModel"] = nextStep.ConfirmModelJson;
                }

                return nextStep.NavigationType switch
                {
                    CmadNavigationType.WelcomeIndex => RedirectToAction("Index", "Welcome"),

                    CmadNavigationType.ConfirmApprenticeshipDetails => RedirectToAction("ConfirmApprenticeshipDetails", "Cmad"),

                    // Default to ConfirmDetils for any other cases
                    _ => RedirectToAction("ConfirmDetails", "Cmad", nextStep.RouteValues)
                };
            }
            else
            {
                return View();
            }
        }

        return RedirectToAction("Error", "Account");
    }

    [Authorize]
    public async Task<IActionResult> TermsAccept()
    {
        var apprenticeId = _apprenticeContext.ApprenticeId;

        if (!string.IsNullOrEmpty(apprenticeId))
        {
            var patch = new JsonPatchDocument<Apprentice>()
                               .Replace(x => x.TermsOfUseAccepted, true);

            await _client.UpdateApprentice(new Guid(apprenticeId), patch);
            _logger.LogInformation($"Apprentice accepted the Terms. ApprenticeId: {apprenticeId}");

            var apprenticeDetails = await _client.GetApprenticeDetails(new Guid(apprenticeId));
            var nextStep = await _commitmentsService.HandleConfirmationStatus(apprenticeDetails, Guid.Parse(apprenticeId));
            if (!string.IsNullOrEmpty(nextStep.ConfirmModelJson))
            {
                TempData["ConfirmModel"] = nextStep.ConfirmModelJson;
            }

            return nextStep.NavigationType switch
            {
                CmadNavigationType.WelcomeIndex => RedirectToAction("Index", "Welcome"),

                CmadNavigationType.ConfirmApprenticeshipDetails => RedirectToAction("ConfirmApprenticeshipDetails", "Cmad"),

                // Default to ConfirmDetils for any other cases
                _ => RedirectToAction("ConfirmDetails", "Cmad", nextStep.RouteValues)
            };
        }

        _logger.LogWarning($"ApprenticeId not found in user claims for Terms TermsAccept.");
        return RedirectToAction("Index", "Login");
    }

    [Authorize]
    public IActionResult TermsDecline()
    {
        var apprenticeId = _apprenticeContext.ApprenticeId;
        _logger.LogInformation($"Apprentice declined the Terms. ApprenticeId: {apprenticeId}");
        return RedirectToAction("SigningOut", "Account");
    }
}