// SPDX-FileCopyrightText: 2026 Space Station 14 Contributors
//
// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Client._Funkystation.VendingMachines.UI;
using Content.Client.VendingMachines;
using Content.Shared.Access.Systems;
using Content.Shared.VendingMachines;
using JetBrains.Annotations;
using Robust.Client.Player;
using Robust.Client.UserInterface;
using System.Linq;
using Content.Shared._Funkystation.VendingMachines;

namespace Content.Client._Funkystation.VendingMachines;

[UsedImplicitly]
public sealed class VendingMachineKeypadBoundUserInterface(EntityUid owner, Enum uiKey)
    : BoundUserInterface(owner, uiKey), IVendingMachineBoundUi
{
    [ViewVariables]
    private VendingMachineKeypadMenu? _menu;

    [ViewVariables]
    private List<VendingMachineInventoryEntry> _cachedInventory = new();

    private int? _pendingSlot;
    private bool _wasEjecting;
    private bool _wasDenying;

    protected override void Open()
    {
        base.Open();

        _menu = this.CreateWindowCenteredLeft<VendingMachineKeypadMenu>();
        _menu.VendingMachineOwner = Owner;
        _menu.User = IoCManager.Resolve<IPlayerManager>().LocalSession?.AttachedEntity;
        _menu.Title = EntMan.GetComponent<MetaDataComponent>(Owner).EntityName;
        _menu.OnCodeEntered += OnCodeEntered;
        _menu.OnAudioPlayed += OnAudioPlayed;
        if (EntMan.TryGetComponent<VendingMachineComponent>(Owner, out var component))
        {
            _wasEjecting = component.Ejecting;
            _wasDenying = component.Denying;
        }
        Refresh();
    }

    public void Refresh()
    {
        var enabled = EntMan.TryGetComponent(Owner, out VendingMachineComponent? bendy) && !bendy.Ejecting;

        var system = EntMan.System<VendingMachineSystem>();
        _cachedInventory = system.GetAllInventory(Owner);

        _menu?.Populate(_cachedInventory, enabled);
        UpdateFeedback();
    }

    public void UpdateAmounts()
    {
        var enabled = EntMan.TryGetComponent(Owner, out VendingMachineComponent? bendy) && !bendy.Ejecting;

        var system = EntMan.System<VendingMachineSystem>();
        _cachedInventory = system.GetAllInventory(Owner);
        _menu?.UpdateAmounts(_cachedInventory, enabled);
        UpdateFeedback();
    }

    private void UpdateFeedback()
    {
        if (_menu == null || !EntMan.TryGetComponent<VendingMachineComponent>(Owner, out var component))
            return;

        var ejecting = component.Ejecting;
        var denying = component.Denying;

        if (ejecting && !_wasEjecting)
        {
            if (_pendingSlot is { } slot)
            {
                _menu.PlayVendAnimation(slot);
                _menu.ShowFeedback(true);
            }
        }
        else if (denying && !_wasDenying && _pendingSlot != null)
        {
            _menu.ShowFeedback(false);
        }

        _wasEjecting = ejecting;
        _wasDenying = denying;
        if (!ejecting && !denying)
            _pendingSlot = null;
    }

    private void OnAudioPlayed(VendingMachineKeypadSound type, float pitch)
    {
        SendMessage(new VendingMachineKeypadAudioMessage(type, pitch));
    }

    private bool OnCodeEntered(int slotIndex)
    {
        var selectedItem = _cachedInventory.ElementAtOrDefault(slotIndex);

        if (selectedItem == null)
            return false;

        // check access
        var playerManager = IoCManager.Resolve<IPlayerManager>();
        if (playerManager.LocalSession?.AttachedEntity is { } player)
        {
            var accessSystem = EntMan.System<AccessReaderSystem>();
            if (!accessSystem.IsAllowed(player, Owner))
            {
                return false;
            }
        }

        _pendingSlot = slotIndex;
        SendPredictedMessage(new VendingMachineEjectMessage(selectedItem.Type, selectedItem.ID));
        return true;
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (!disposing)
            return;

        if (_menu == null)
            return;

        _menu.OnCodeEntered -= OnCodeEntered;
        _menu.OnAudioPlayed -= OnAudioPlayed;
        _menu.OnClose -= Close;
        _menu.Close();
    }
}
