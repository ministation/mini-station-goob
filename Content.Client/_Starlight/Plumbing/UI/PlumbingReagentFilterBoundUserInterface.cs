using Content.Shared._Starlight.Plumbing;
using JetBrains.Annotations;
using Robust.Client.UserInterface;

namespace Content.Client._Starlight.Plumbing.UI;

[UsedImplicitly]
public sealed class PlumbingReagentFilterBoundUserInterface : BoundUserInterface
{
    private PlumbingReagentFilterWindow? _window;

    public PlumbingReagentFilterBoundUserInterface(EntityUid owner, Enum uiKey) : base(owner, uiKey)
    {
    }

    protected override void Open()
    {
        base.Open();

        _window = this.CreateWindow<PlumbingReagentFilterWindow>();

        _window.OnToggle += OnToggle;
        _window.OnAddReagent += OnAddReagent;
        _window.OnRemoveReagent += OnRemoveReagent;
        _window.OnClear += OnClear;
    }

    private void OnToggle(bool enabled)
        => SendMessage(new PlumbingReagentFilterToggleMessage(enabled));

    private void OnAddReagent(string reagentId)
        => SendMessage(new PlumbingReagentFilterAddReagentMessage(reagentId));

    private void OnRemoveReagent(string reagentId)
        => SendMessage(new PlumbingReagentFilterRemoveReagentMessage(reagentId));

    private void OnClear()
        => SendMessage(new PlumbingReagentFilterClearMessage());

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);

        if (_window == null || state is not PlumbingReagentFilterBoundUserInterfaceState cast)
            return;

        _window.UpdateState(cast);
    }
}
