# Katorga Rebalance Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Make both katorga camps immediately playable without admin-provided skills or equipment, with useful research/production infrastructure, sustainable power, and a less punishing ore-to-sentence conversion.

**Architecture:** Keep the existing ban and map-loading systems unchanged. Adjust only job/starting-gear prototypes, the katorga CVar default, and two grid-only maps; add one map regression fixture and a katorga-specific RTG prototype. Develop in a clean worktree based on the current `HEAD`, never in the dirty `lavaland-drake-arena` checkout.

**Tech Stack:** C# 14 / NUnit integration tests, RobustToolbox entity prototypes, YAML grid maps, .NET, Git/GitHub CLI.

## Global Constraints

- `mini.katorga.points_to_time` must become exactly `0.0025d`; the passive sentence multiplier stays `2.0d`.
- Starting gear uses `MiningDrill`, not `MiningDrillDiamond` or `Pickaxe`.
- `Prisoner`, `KatorgaMiner`, and `KatorgaFreeman` receive exactly the added skills `Shooting` and `Butchering`.
- Each camp gets one `ComputerResearchAndDevelopment`, one `CargoTechFab`, one `EngineeringTechFab`, and three `KatorgaGeneratorRTG` units at `50000` W each.
- The research console must not retain its inherited `Research` access requirement.
- Keep both files grid-only and preserve all existing spawn points, ore processors, R&D servers, lathes, silos, and medical techfabs.
- Do not include unrelated dirty-worktree changes in commits or the PR.

---

### Task 1: Isolated worktree and regression tests

**Files:**
- Create: `Content.IntegrationTests/Tests/_Mini/KatorgaRebalanceTest.cs`
- Copy: `docs/superpowers/specs/2026-12-06-katorga-rebalance-design.md`
- Copy: `docs/superpowers/plans/2026-12-06-katorga-rebalance.md`

**Interfaces:**
- Consumes: existing `MapLoaderSystem.TryLoadGrid`, `JobPrototype.Skills`, `StartingGearPrototype.Inhand`, `PowerSupplierComponent.MaxSupply`.
- Produces: regression coverage used by Tasks 2 and 3.

- [ ] **Step 1: Create the clean worktree**

```bash
git worktree add .tmp/katorga-rebalance -b feat/katorga-rebalance-pr origin/master
```

Copy the already approved design and this plan into the same relative paths inside `.tmp/katorga-rebalance`. Run all subsequent commands with `cwd=C:/ss14/mini-station-goob/.tmp/katorga-rebalance`.

- [ ] **Step 2: Write the failing regression fixture**

The fixture asserts the following concrete behavior:

- `KatorgaInmateGear.Inhand` contains `MiningDrill` and `KatorgaProtoKineticAccelerator`, but not `Pickaxe`.
- `Prisoner`, `KatorgaMiner`, and `KatorgaFreeman` have `Skills.Shooting` and `Skills.Butchering`.
- A player sent to katorga by a real temporary server ban has both skills on the spawned body, proving `KatorgaSystem.ReplaceJob` applies them outside the standard job-spawn path.
- `MiniCCVars.KatorgaPointsToTime` reads as `0.0025d`.
- Both maps load with `MapLoaderSystem.TryLoadGrid` and `DeserializationOptions.Default`.
- Each map contains `KatorgaOreProcessor`, `CargoTechFab`, `EngineeringTechFab`, `ResearchAndDevelopmentServer`, one access-free `ComputerResearchAndDevelopment`, three `KatorgaGeneratorRTG` with `PowerSupplierComponent.MaxSupply == 50000f`, and the correct faction spawn.

- [ ] **Step 3: Run the fixture and confirm the intended failures**

```bash
dotnet test Content.IntegrationTests/Content.IntegrationTests.csproj --filter "FullyQualifiedName~Content.IntegrationTests.Tests._Mini.KatorgaRebalanceTest"
```

Expected: equipment test fails on drill/skills/CVar; map cases fail on research/production/RTG. Fix only test API usage if compilation fails.

### Task 2: Starting equipment, skills, and ore conversion

**Files:**
- Modify: `Resources/Prototypes/_Mini/Roles/katorga.yml`
- Modify: `Content.Shared/_Mini/CCvars/MiniCCVars.cs:1030-1035`
- Modify: `Content.Server/_Mini/Katorga/KatorgaSystem.cs`

**Interfaces:**
- Consumes: Task 1 prototype assertions.
- Produces: `KatorgaInmateGear` with `MiningDrill`; three katorga jobs with `Shooting` and `Butchering`; default ore divisor `0.0025d`.

- [ ] **Step 1: Apply the minimal prototype changes**

In `KatorgaInmateGear.inhand`, replace:

```yaml
    - Pickaxe
```

with:

```yaml
    - MiningDrill
```

Add to each of `Prisoner`, `KatorgaMiner`, and `KatorgaFreeman`:

```yaml
  skills:
  - Shooting
  - Butchering
```

Change the CVar declaration to:

```csharp
    public static readonly CVarDef<double> KatorgaPointsToTime =
        CVarDef.Create("mini.katorga.points_to_time", 0.0025d, CVar.SERVERONLY);
```

Inject `Content.Server._CorvaxGoob.Skills.SkillsSystem` into `KatorgaSystem` and, after resolving `jobProto` in `ReplaceJob`, apply the faction job skills just as the standard spawn path does:

```csharp
_skills.GrantSkill(mob, jobProto.Skills, true);
```

- [ ] **Step 2: Run the focused non-map regression**

```bash
dotnet test Content.IntegrationTests/Content.IntegrationTests.csproj --filter "FullyQualifiedName~Content.IntegrationTests.Tests._Mini.KatorgaRebalanceTest.StartingGearJobsAndOreRateAreSelfSufficient"
```

Expected: PASS. The map tests may remain red until Task 3.

- [ ] **Step 3: Commit the working first slice**

```bash
git add Content.IntegrationTests/Tests/_Mini/KatorgaRebalanceTest.cs Content.Server/_Mini/Katorga/KatorgaSystem.cs Resources/Prototypes/_Mini/Roles/katorga.yml Content.Shared/_Mini/CCvars/MiniCCVars.cs docs/superpowers/specs/2026-12-06-katorga-rebalance-design.md docs/superpowers/plans/2026-12-06-katorga-rebalance.md
git commit -m "Каторга: рабочий стартовый комплект и щедрая отработка руды"
```

### Task 3: Research, departmental techfabs, and continuous power on both maps

**Files:**
- Modify: `Resources/Prototypes/_Mini/Entities/Structures/Machine/katorga.yml`
- Modify: `Resources/Maps/_Mini/katorga.yml`
- Modify: `Resources/Maps/_Mini/katorga_free.yml`

**Interfaces:**
- Consumes: `GeneratorRTG`, `ComputerResearchAndDevelopment`, `CargoTechFab`, `EngineeringTechFab` prototypes.
- Produces: `KatorgaGeneratorRTG` at 50 kW and identical working infrastructure in both camps.

- [ ] **Step 1: Add the 50 kW RTG prototype**

Append to `Resources/Prototypes/_Mini/Entities/Structures/Machine/katorga.yml`:

```yaml
- type: entity
  id: KatorgaGeneratorRTG
  parent: GeneratorRTG
  suffix: Каторга, 50 кВт
  components:
    - type: PowerSupplier
      supplyRate: 50000
```

- [ ] **Step 2: Replace generators in both maps without moving them**

In each map, replace the single `proto: GeneratorBasic15kW` heading with:

```yaml
- proto: KatorgaGeneratorRTG
```

Keep existing uid `455`, `456`, `457` and their transforms unchanged.

- [ ] **Step 3: Install the research console in both maps**

Append to each map before the final `...`:

```yaml
- proto: ComputerResearchAndDevelopment
  entities:
  - uid: 4001
    components:
    - type: Transform
      parent: 2
      rot: 3.141592653589793 rad
      pos: -23.5,-28.5
    missingComponents:
    - AccessReader
```

- [ ] **Step 4: Replace two non-critical reinforced tables with the needed techfabs**

In each map, remove uid `1226` from `TableReinforced` and add:

```yaml
- proto: CargoTechFab
  entities:
  - uid: 1226
    components:
    - type: Transform
      parent: 2
      pos: -16.5,-27.5
```

Remove uid `1229` from `TableReinforced` and add:

```yaml
- proto: EngineeringTechFab
  entities:
  - uid: 1229
    components:
    - type: Transform
      parent: 2
      pos: -21.5,-28.5
```

Do not duplicate these uids in the remaining `TableReinforced` group.

- [ ] **Step 5: Run the map regression cases**

```bash
dotnet test Content.IntegrationTests/Content.IntegrationTests.csproj --filter "FullyQualifiedName~Content.IntegrationTests.Tests._Mini.KatorgaRebalanceTest.MapsContainResearchProductionAndSustainablePower"
```

Expected: both test cases PASS, including three 50 kW generators and an access-free R&D console per camp.

- [ ] **Step 6: Commit the map slice**

```bash
git add Resources/Prototypes/_Mini/Entities/Structures/Machine/katorga.yml Resources/Maps/_Mini/katorga.yml Resources/Maps/_Mini/katorga_free.yml
git commit -m "Каторга: самодостаточные лагеря и постоянное питание"
```

### Task 4: Full validation, changelog, and PR

**Files:**
- Modify: `Resources/Changelog/ChangelogMini.yml` only if it is clean in the isolated worktree
- Modify: `docs/superpowers/plans/2026-12-06-katorga-rebalance.md` to check completed steps

**Interfaces:**
- Consumes: all previous prototype and map changes.
- Produces: verified commits and a focused pull request.

- [ ] **Step 1: Run the complete new fixture and YAML validation**

```bash
dotnet test Content.IntegrationTests/Content.IntegrationTests.csproj --filter "FullyQualifiedName~Content.IntegrationTests.Tests._Mini.KatorgaRebalanceTest"
dotnet run --project Content.YAMLLinter/Content.YAMLLinter.csproj
```

Expected: all new tests PASS and YAML Linter exits `0` without new errors.

- [ ] **Step 2: Build the affected projects**

```bash
dotnet build Content.IntegrationTests/Content.IntegrationTests.csproj --no-restore
```

Expected: exit `0`, no compilation errors.

- [ ] **Step 3: Add the player-facing changelog entry**

```yaml
- author: Mini Station
  changes:
    - type: Tweak
      message: Каторга - выдаём шахтёрский бур и навыки утилизатора сразу, руда сокращает срок вчетверо сильнее
    - type: Add
      message: В оба лагеря каторги добавлены консоль РнД, карго- и инженерный техфабы
    - type: Fix
      message: Питание каторги переведено на автономные генераторы суммарно по 150 кВт - свет больше не гаснет из-за хронического дефицита
  id: 313
  time: '2026-12-06T11:45:34.0000000+00:00'
```

```bash
git add Resources/Changelog/ChangelogMini.yml docs/superpowers/plans/2026-12-06-katorga-rebalance.md
git commit -m "Каторга: changelog ребаланса лагерей"
```

- [ ] **Step 4: Inspect the exact PR diff and repository state**

```bash
git status --short
git diff --stat HEAD~3..HEAD
git diff --check HEAD~3..HEAD
git log -3 --oneline
```

Expected: only katorga files, its regression fixture, approved spec/plan, and changelog; no whitespace errors or unrelated files.

- [ ] **Step 5: Push and open the PR**

```bash
git push -u origin feat/katorga-rebalance-pr
gh pr create --repo ministation/mini-station-goob --base master --head feat/katorga-rebalance-pr --title "Каторга: ребаланс снаряжения, лагерей и отработки" --body "## Изменения
- бур, стрельба и разделка выдаются сразу;
- выплата за руду увеличена вчетверо;
- в обоих лагерях есть РнД, карго- и инженерный техфабы;
- автономное питание 150 кВт на лагерь.

## Проверки
- KatorgaRebalanceTest;
- Content.YAMLLinter;
- сборка Content.IntegrationTests."
```

Expected: PR URL. If `gh` lacks authentication, use the existing Git credential for the push and an already authenticated browser session for the same create-PR operation. Never print, read, or request tokens in chat. If neither route is authenticated, stop after the successful push and report the exact compare URL instead of claiming a PR was created.
