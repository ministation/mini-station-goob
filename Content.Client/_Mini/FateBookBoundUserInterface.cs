// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared._Mini;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Maths;

namespace Content.Client._Mini;

public sealed class FateBookWindow : DefaultWindow
{
    public readonly BoxContainer Rows = new() { Orientation = BoxContainer.LayoutOrientation.Vertical };

    public FateBookWindow()
    {
        Title = Loc.GetString("fate-title");
        MinSize = new(680, 330);
        var scroll = new ScrollContainer();
        scroll.AddChild(Rows);
        Contents.AddChild(scroll);
    }
}

public sealed class FateBookBoundUserInterface(EntityUid owner, Enum key) : BoundUserInterface(owner, key)
{
    private FateBookWindow? _window;

    protected override void Open()
    {
        base.Open();
        _window = this.CreateWindow<FateBookWindow>();
        Render(State as FateBookState);
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);
        Render((FateBookState) state);
    }

    private void Render(FateBookState? state)
    {
        if (_window == null)
            return;

        var rows = _window.Rows;
        rows.RemoveAllChildren();
        rows.AddChild(new Label { Text = Loc.GetString("fate-help") });
        if (state == null)
            return;

        foreach (var entry in state.Entries)
        {
            rows.AddChild(new Label { Text = entry.Name, FontColorOverride = Color.Gold });
            var row = new BoxContainer();
            rows.AddChild(row);
            Add(FateSpell.Float, entry.Floating ? "fate-ground" : "fate-float");
            if (entry.CanBreathe)
                Add(FateSpell.Breath, entry.Suffocating ? "fate-air" : "fate-choke");
            if (entry.CanBlind)
                Add(FateSpell.Blind, entry.Blinded ? "fate-sight" : "fate-blind");
            Add(FateSpell.Stun, "fate-stun");
            Add(FateSpell.Heal, "fate-heal");
            Add(FateSpell.Recall, "fate-recall");
            Add(FateSpell.Release, "fate-release");

            row = new BoxContainer();
            rows.AddChild(row);
            Add(FateSpell.Sparks, "fate-sparks");
            Add(FateSpell.Swap, "fate-swap");
            Add(FateSpell.Flip, "fate-flip");
            Add(FateSpell.Laugh, "fate-laugh");
            Add(FateSpell.Rainbow, "fate-rainbow");
            Add(FateSpell.Bark, "fate-bark");
            Add(FateSpell.Scramble, "fate-scramble");

            row = new BoxContainer();
            rows.AddChild(row);
            row.AddChild(new Label { Text = Loc.GetString("fate-throw") });
            Add(FateSpell.Throw, "fate-n", Direction.North);
            Add(FateSpell.Throw, "fate-ne", Direction.NorthEast);
            Add(FateSpell.Throw, "fate-e", Direction.East);
            Add(FateSpell.Throw, "fate-se", Direction.SouthEast);
            Add(FateSpell.Throw, "fate-s", Direction.South);
            Add(FateSpell.Throw, "fate-sw", Direction.SouthWest);
            Add(FateSpell.Throw, "fate-w", Direction.West);
            Add(FateSpell.Throw, "fate-nw", Direction.NorthWest);

            void Add(FateSpell spell, string label, Direction direction = Direction.Invalid)
            {
                var button = new Button { Text = Loc.GetString(label), HorizontalExpand = true };
                button.OnPressed += _ => SendMessage(new FateBookMessage(entry.Target, spell, direction));
                row.AddChild(button);
            }
        }
    }
}
