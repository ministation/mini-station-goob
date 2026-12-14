// SPDX-FileCopyrightText: 2026 Space Station 14 Contributors
//
// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using Robust.Client.UserInterface.RichText;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Utility;
using Robust.Shared.IoC;
using Content.Client.Paper.UI;
using Robust.Client.Graphics;

namespace Content.Client.UserInterface.RichText;

/// <summary>
/// Converts [signature] tags into clickable buttons that sign with the player's name.
/// </summary>
public sealed class SignatureTagHandler : IMarkupTagHandler
{
    public string Name => "signature";
    private static int _signatureCounter = 0;
    
    /// <summary>
    /// Font line height set by PaperWindow to ensure buttons match text height
    /// </summary>
    public static float FontLineHeight { get; set; } = 16.0f; // Default fallback

    private static int GetSignatureIndex(MarkupNode node) => _signatureCounter++;

    /// <summary>
    /// Resets the signature counter to ensure consistent indexing across renders.
    /// </summary>
    public static void ResetSignatureCounter() => _signatureCounter = 0;

    public SignatureTagHandler()
    {
        IoCManager.InjectDependencies(this);
    }

    public void PushDrawContext(MarkupNode node, MarkupDrawingContext context) { }
    public void PopDrawContext(MarkupNode node, MarkupDrawingContext context) { }
    public string TextBefore(MarkupNode node) => "";
    public string TextAfter(MarkupNode node) => "";

    /// <summary>
    /// Creates a clickable signature button to replace the [signature] tag.
    /// </summary>
    public bool TryCreateControl(MarkupNode node, [NotNullWhen(true)] out Control? control)
    {
        var btn = new Button
        {
            Text = Loc.GetString("paper-signature-sign-button"),
            MinSize = new Vector2(48, FontLineHeight + 4),
            MaxSize = new Vector2(48, FontLineHeight + 4),
            Margin = new Thickness(1, 2, 1, 2),
            StyleClasses = { "ButtonSquare" },
            TextAlign = Label.AlignMode.Center
        };

        var signatureIndex = GetSignatureIndex(node);
        btn.Name = $"signature_{signatureIndex}";

        btn.OnPressed += _ =>
        {
            // Find the PaperWindow parent
            var parent = btn.Parent;
            while (parent != null && parent is not PaperWindow)
                parent = parent.Parent;

            if (parent is PaperWindow paperWindow)
            {
                // Send signature request to server instead of handling client-side
                if (PaperWindow.TryGetTagIndex(btn.Name, "signature_", out var signatureIndex))
                    paperWindow.SendSignatureRequest(signatureIndex);
            }
        };

        control = btn;
        return true;
    }


}
