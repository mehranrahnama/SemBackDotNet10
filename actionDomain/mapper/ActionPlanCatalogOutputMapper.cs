using SemBackDotNet10.actionDomain.model.dto;
using SemBackDotNet10.actionDomain.model.entity;

namespace SemBackDotNet10.actionDomain.mapper;

public static class ActionPlanCatalogOutputMapper
{
    public static ActionPlanCatalogDto Map(ActionPlanCatalog catalog)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        var payeshgar = catalog.Payeshgar;
        var modir = catalog.Modir;
        return new ActionPlanCatalogDto
        {
            Id = catalog.Id, Code = catalog.Code, Description = catalog.Description,
            StartDate = catalog.StartDate, EndDate = catalog.EndDate, TotalBudget = catalog.TotalBudget,
            ActionConfirmStatus = catalog.Confirmstatus, LevelId = catalog.PlaningLevel?.Id,
            DesLevel = catalog.PlaningLevel?.DesLevel, DesThreeChar = catalog.PlaningLevel?.DesThreeChar,
            AddToSupremeLevel = catalog.AddToSupremeLevel, DeleteStatus = catalog.DeleteStatus,
            PayeshgarId = payeshgar?.UserId,
            Payeshgar = payeshgar is null ? null : string.Join(' ', new[] { payeshgar.NameF, payeshgar.FamilyF }.Where(part => !string.IsNullOrWhiteSpace(part))),
            ModirId = modir?.UserId,
            Modir = modir is null ? null : string.Join(' ', new[] { modir.NameF, modir.FamilyF }.Where(part => !string.IsNullOrWhiteSpace(part))),
            OutCome = catalog.OutCome, CreateDate = catalog.Createddate
        };
    }
}
