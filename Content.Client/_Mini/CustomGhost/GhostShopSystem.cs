// SPDX-FileCopyrightText: 2026 Space Station 14 Contributors
//
// SPDX-License-Identifier: LicenseRef-MiniStation-1.0

using Content.Shared._Mini.CustomGhost;
using Content.Client.Resources;
using Robust.Client.Console;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations;
using Robust.Shared.Utility;

namespace Content.Client._Mini.CustomGhost;

public sealed class GhostShopSystem : EntitySystem
{
    [Dependency] private readonly IResourceCache _resourceCache = default!;
    [Dependency] private readonly SpriteSystem _sprite = default!;

    private GhostShopWindow? _window;
    private float _pollAccumulator;
    private bool _embedded;
    private bool _stateRequested;

    /// <summary>Пока магазин открыт - перепросить состояние раз в 30 секунд, чтобы таймер
    /// карточки за наигранное время синхронизировался с серверным счётчиком.</summary>
    private const float ShopPollInterval = 30f;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<GhostShopStateEvent>(OnShopState);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        if (_embedded || _window is not { IsOpen: true })
            return;

        _pollAccumulator += frameTime;
        if (_pollAccumulator < ShopPollInterval)
            return;

        _pollAccumulator = 0;
        RaiseNetworkEvent(new GhostShopOpenRequestEvent());
    }

    public void OpenShop()
    {
        if (_embedded)
        {
            RaiseNetworkEvent(new GhostShopOpenRequestEvent());
            return;
        }

        _embedded = false;
        _stateRequested = true;
        _window?.Dispose();
        _window = new GhostShopWindow(this);
        _window.OpenCentered();
        RaiseNetworkEvent(new GhostShopOpenRequestEvent());
    }

    /// <summary>
    /// Creates the shop window without opening it, so the lobby shop can host its contents in a tab.
    /// </summary>
    public GhostShopWindow CreateEmbeddedWindow()
    {
        _embedded = true;
        _stateRequested = true;
        RaiseNetworkEvent(new GhostShopOpenRequestEvent());

        if (_window is { Disposed: false })
            return _window;

        _window = new GhostShopWindow(this);
        return _window;
    }

    public void ReleaseEmbeddedWindow()
    {
        if (!_embedded)
            return;

        _embedded = false;
        _stateRequested = false;
        _window?.Dispose();
        _window = null;
    }

    public void RequestBuy(string themeId)
    {
        RaiseNetworkEvent(new GhostShopBuyRequestEvent(themeId));
    }

    public void RequestSelect(string? themeId)
    {
        if (themeId == "GhostThemeDefault")
            themeId = null;
        RaiseNetworkEvent(new GhostShopSelectRequestEvent(themeId));
    }

    public Texture? GetIconTexture(string rsiPath, string state)
    {
        // Theme folders are ordinary RSI directories (meta.json), so take one frame of the requested
        // state. Loading the png straight from the folder draws the whole sheet: every direction and
        // animation frame at once, which looked like all the states were shown on one card.
        var path = new ResPath(rsiPath);
        if (_resourceCache.TryGetResource<RSIResource>(SpriteSpecifierSerializer.TextureRoot / path, out var rsi)
            && rsi.RSI.TryGetState(state, out _))
        {
            return _sprite.Frame0(new SpriteSpecifier.Rsi(path, state));
        }

        // Folders without RSI metadata: fall back to a bare png, preferring the single frame one.
        foreach (var suffix in new[] { "/icon.png", "/animated.png", "/ghost.png" })
        {
            if (_resourceCache.TryGetResource<TextureResource>(new ResPath(ToTexturePath(rsiPath) + suffix), out var res))
                return res.Texture;
        }

        return null;
    }

    /// <summary>
    /// RSI specifier for an animated theme icon, or null when the theme has no usable RSI state.
    /// </summary>
    public SpriteSpecifier? GetIconSpecifier(string rsiPath, string state)
    {
        var path = new ResPath(rsiPath);
        var texturePath = SpriteSpecifierSerializer.TextureRoot / path;
        if (!_resourceCache.TryGetResource<RSIResource>(texturePath, out var rsi) || !rsi.RSI.TryGetState(state, out _))
            return null;

        return new SpriteSpecifier.Rsi(texturePath, state);
    }

    public static string ToTexturePath(string rsiPath)
    {
        var rooted = rsiPath.StartsWith('/') ? rsiPath : "/" + rsiPath;
        return rooted.StartsWith("/Textures/") ? rooted : "/Textures" + rooted;
    }

    private void OnShopState(GhostShopStateEvent ev)
    {
        if (_embedded)
        {
            _window?.UpdateState(ev);
            return;
        }

        if (_window == null || !_window.IsOpen)
        {
            if (!_stateRequested)
                return;

            _window?.Close();
            _window = new GhostShopWindow(this);
            _window.OpenCentered();
        }

        _window.UpdateState(ev);
    }
}
