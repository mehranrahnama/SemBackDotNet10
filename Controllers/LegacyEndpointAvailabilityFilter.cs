using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Filters;
using global::Common.controller;
using global::Common.logging;
using global::Common.service.interf;
using SemBackDotNet10.actionDomain.controller;
using SemBackDotNet10.actionDomain.service.interf;
using SemBackDotNet10.basicDomain.service;
using SemBackDotNet10.camundaDomain.controller;
using SemBackDotNet10.camundaDomain.service.interf;
using SemBackDotNet10.service.impl;

namespace SemBackDotNet10.Controllers;

public sealed class LegacyEndpointAvailabilityFilter : IResourceFilter
{
    private static readonly Dictionary<Type, Type[]> Dependencies = new()
    {
        [typeof(CartableRoyalVisionController)] = [typeof(ICartableRoyalVisionControllerService)],
        [typeof(CommentController)] = [typeof(CommentService)],
        [typeof(ReportController)] = [typeof(IReportControllerService), typeof(IReportFileTimestamp)],
        [typeof(StimulsoftReportController)] = [typeof(IStimulsoftReportRenderer)],
        [typeof(TicketController)] = [typeof(TicketService)],
        [typeof(LogController)] = [typeof(LogService), typeof(IMeasureLogControllerService), typeof(IActionLogControllerService)],
        [typeof(ActionActPlanController)] = [typeof(IActionActPlanService), typeof(IActionPlanActivityService)],
        [typeof(CamundaIntegrationController)] = [typeof(ICamundaService), typeof(ICamundaIntegrationService)],
        [typeof(PoopakController)] = [typeof(IPoopakService)],
        [typeof(SystemConfigurationController)] = [typeof(SystemConfigurationServiceImpl)]
    };

    public void OnResourceExecuting(ResourceExecutingContext context)
    {
        if (context.ActionDescriptor is not ControllerActionDescriptor action ||
            !Dependencies.TryGetValue(action.ControllerTypeInfo.AsType(), out var required)) return;
        var registrations = context.HttpContext.RequestServices.GetRequiredService<IServiceProviderIsService>();
        if (required.All(registrations.IsService)) return;
        context.HttpContext.Response.Headers.CacheControl = "no-store";
        context.Result = new JsonResult(new { error = "FEATURE_NOT_CONFIGURED" })
        {
            StatusCode = StatusCodes.Status503ServiceUnavailable
        };
    }

    public void OnResourceExecuted(ResourceExecutedContext context) { }
}
