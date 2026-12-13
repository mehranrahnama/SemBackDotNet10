#!/usr/bin/env python3
"""Verify Stage56 source boundaries against the Stage55 release archive."""
import argparse
from pathlib import Path
from zipfile import ZipFile

parser = argparse.ArgumentParser(description=__doc__)
parser.add_argument("baseline", type=Path, help="SemBackDotNet10-Stage55.zip")
parser.add_argument("source", type=Path, help="Stage56 source directory")
args = parser.parse_args()
root = args.source
changed = {
    "actionDomain/repository/ActionPlanEfRepository.cs",
    "actionDomain/repository/ActionPlanPlanningWriter.cs",
    "actionDomain/repository/IActionPlanRepository.cs",
    "actionDomain/service/impl/ActionActPlanServiceImpl.cs",
    "actionDomain/service/impl/ActionPlanServiceImpl.cs",
    "actionDomain/service/interf/IActionPlanService.cs",
}
with ZipFile(args.baseline) as archive:
    names = [n for n in archive.namelist() if n.startswith("SemBackDotNet10/")
             and not n.endswith("/") and not n.startswith("SemBackDotNet10/migration/verification/")]
    differences = {n.split("/", 1)[1] for n in names
                   if (root / n.split("/", 1)[1]).read_bytes() != archive.read(n)}
assert differences == changed, differences ^ changed
print("PASS: baseline changes confined to the six expected Action sources; host, controllers, SQL and probe unchanged")

def text(path):
    return (root / path).read_text(encoding="utf-8-sig")

service = text("actionDomain/service/impl/ActionPlanServiceImpl.cs")
writer = text("actionDomain/repository/ActionPlanPlanningWriter.cs")
repo = text("actionDomain/repository/ActionPlanEfRepository.cs")
status = text("actionDomain/service/impl/ActionPlanPlanningStatusStager.cs")
workflow = text("actionDomain/service/impl/ActionActPlanServiceImpl.cs")
host = text("Program.cs")
assert "HasActiveSupremeLevelAction(actionPlanCatalogId)" in service
assert all(token not in service for token in ("ActionPlanPlanningWriter", "ActionTaskUrlBuilder", "ActionPlanPlanningStatusStager"))
assert "catalogId is long id && db.DomainActionPlans.Any" in repo
assert "x.DeleteStatus == false && x.AddToSupremeLevel == true" in repo
assert all(token not in host for token in ("ActionPlanPlanningWriter", "ActionTaskUrlBuilder", "ActionPlanPlanningStatusStager", "ActionActPlanServiceImpl"))
print("PASS: read query uses the existing repository and no planning writer is registered in the host")
assert "unitOfWork.UsesContext(db)" in writer and "writer.UsesUnitOfWork(unitOfWork)" in status
assert "SaveChanges(" not in writer and "SaveChanges(" not in status
execute = workflow.index("_planningUnitOfWork.Execute(() =>")
assert workflow.index("_planningStatus.EnsurePlanningContext(_planningUnitOfWork);") < execute
assert workflow.count("_planningStatus.Stage(") == 3 and "_planningStatus.Stage(" not in workflow[:execute]
print("PASS: source retains all three staging sites after the context check and has no independent write flush in the stager")
