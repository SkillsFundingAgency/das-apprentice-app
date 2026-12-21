using AutoFixture.NUnit3;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.JsonPatch;
using Microsoft.AspNetCore.Mvc;
using Moq;
using NUnit.Framework;
using SFA.DAS.ApprenticeApp.Domain.Interfaces;
using SFA.DAS.ApprenticeApp.Domain.Models;
using SFA.DAS.ApprenticeApp.Pwa.Controllers;
using SFA.DAS.ApprenticeApp.Pwa.Helpers;
using SFA.DAS.ApprenticeApp.Pwa.Models;
using SFA.DAS.ApprenticeApp.Pwa.Services;
using SFA.DAS.Testing.AutoFixture;
using System;
using System.Threading.Tasks;

namespace SFA.DAS.ApprenticeApp.Pwa.UnitTests.Controllers.Account
{
    public class WhenRecordingAppLogin
    {
        [MoqInlineAutoData(true)]
        [MoqInlineAutoData(false)]
        public async Task Then_The_Login_Time_Is_Recorded_Whether_Or_Not_Terms_Are_Accepted(
            bool termsAccepted,
            [Frozen] Mock<IOuterApiClient> client,
            [Frozen] Mock<IApprenticeContext> apprenticeContext,
            [Frozen] Mock<ICommitmentsService> commitmentsService,
            [Greedy] AccountController controller)
        {
            var apprenticeId = Guid.NewGuid();
            SetUpSignedInApprentice(apprenticeId, termsAccepted, client, apprenticeContext, commitmentsService, controller);
            JsonPatchDocument<Apprentice>? sentPatch = null;
            client.Setup(x => x.UpdateApprentice(apprenticeId, It.IsAny<JsonPatchDocument<Apprentice>>()))
                .Callback<Guid, JsonPatchDocument<Apprentice>>((_, patch) => sentPatch = patch)
                .Returns(Task.CompletedTask);
            var before = DateTime.UtcNow;

            await controller.Authenticated();

            client.Verify(x => x.UpdateApprentice(apprenticeId, It.IsAny<JsonPatchDocument<Apprentice>>()), Times.Once);
            sentPatch!.Operations.Should().ContainSingle();
            var operation = sentPatch.Operations[0];
            operation.op.Should().Be("replace");
            operation.path.Should().BeEquivalentTo("/AppLastLoggedIn");
            ((DateTime)operation.value).Should().BeOnOrAfter(before).And.BeOnOrBefore(DateTime.UtcNow);
        }

        [Test, MoqAutoData]
        public async Task Then_A_Failure_To_Record_The_Login_Does_Not_Stop_The_Apprentice_Signing_In(
            [Frozen] Mock<IOuterApiClient> client,
            [Frozen] Mock<IApprenticeContext> apprenticeContext,
            [Frozen] Mock<ICommitmentsService> commitmentsService,
            [Greedy] AccountController controller)
        {
            var apprenticeId = Guid.NewGuid();
            SetUpSignedInApprentice(apprenticeId, true, client, apprenticeContext, commitmentsService, controller);
            client.Setup(x => x.UpdateApprentice(apprenticeId, It.IsAny<JsonPatchDocument<Apprentice>>()))
                .ThrowsAsync(new Exception("Outer API unavailable"));

            var result = await controller.Authenticated() as RedirectToActionResult;

            result.Should().NotBeNull();
            result!.ControllerName.Should().Be("Welcome");
            result.ActionName.Should().Be("Index");
        }

        private static void SetUpSignedInApprentice(
            Guid apprenticeId,
            bool termsAccepted,
            Mock<IOuterApiClient> client,
            Mock<IApprenticeContext> apprenticeContext,
            Mock<ICommitmentsService> commitmentsService,
            AccountController controller)
        {
            apprenticeContext.Setup(x => x.ApprenticeId).Returns(apprenticeId.ToString());
            controller.ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() };

            var apprenticeDetails = new ApprenticeDetails
            {
                Apprentice = new Apprentice { ApprenticeId = apprenticeId, TermsOfUseAccepted = termsAccepted }
            };
            client.Setup(x => x.GetApprenticeDetails(apprenticeId)).ReturnsAsync(apprenticeDetails);
            commitmentsService
                .Setup(x => x.HandleConfirmationStatus(apprenticeDetails, apprenticeId))
                .ReturnsAsync(new CmadNavigationResult { NavigationType = CmadNavigationType.WelcomeIndex });
        }
    }
}
