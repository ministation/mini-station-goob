// SPDX-License-Identifier: AGPL-3.0-or-later

using Robust.Shared.Map.Components;

namespace Content.Server._Mini.GridNaming;

/// <summary>
/// Replaces the engine default "grid" name with a localized name (RU: "обломок"),
/// so debris, salvage wrecks and map grids are shown in Russian instead of "grid".
/// </summary>
public sealed class GridNameSystem : EntitySystem
{
    [Dependency] private readonly MetaDataSystem _metaData = default!;

    public override void Initialize()
    {
        base.Initialize();
        // Runtime grids created via CreateGridEntity never receive MapInitEvent; GridStartupEvent
        // is raised for every grid without colliding with SharedMapSystem's ComponentStartup handler.
        SubscribeLocalEvent<SharedMapSystem.GridStartupEvent>(OnGridStartup);
        SubscribeLocalEvent<MapGridComponent, MapInitEvent>(OnGridMapInit);
    }

    private void OnGridStartup(SharedMapSystem.GridStartupEvent ev)
    {
        LocalizeDefaultName(ev.EntityUid);
    }

    private void OnGridMapInit(EntityUid uid, MapGridComponent component, MapInitEvent args)
    {
        LocalizeDefaultName(uid);
    }

    private void LocalizeDefaultName(EntityUid uid)
    {
        if (!string.Equals(MetaData(uid).EntityName, "grid", StringComparison.Ordinal))
            return;

        _metaData.SetEntityName(uid, Loc.GetString("grid-default-name"));
    }
}
