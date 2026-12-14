// SPDX-FileCopyrightText: 2026 Space Station 14 Contributors
//
// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Numerics;
using System.Diagnostics.CodeAnalysis;
using Robust.Client.UserInterface.RichText;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface;
using Robust.Shared.Utility;
using Content.Client.Paper.UI;
using Robust.Client.Graphics;

namespace Content.Client.UserInterface.RichText;

/// <summary>
/// Converts [form] tags into clickable buttons that open fill-in dialogs.
/// </summary>
public sealed class FormTagHandler : IMarkupTagHandler
{
    public string Name => "form";

    public bool CanHandle(MarkupNode node) => node.Name == "form" || node.Value.StringValue?.StartsWith("__FORM_") == true;

    private static int _formCounter = 0;
    private static readonly Dictionary<string, int> _formPositions = new();
    private static string _lastText = "";
    
    /// <summary>
    /// Font line height set by PaperWindow to ensure buttons match text height
    /// </summary>
    public static float FontLineHeight { get; set; } = 16.0f; // Default fallback

    private static int GetFormIndex(MarkupNode node) => _formCounter++;

    /// <summary>
    /// Resets the form counter to ensure consistent indexing across renders.
    /// </summary>
    public static void ResetFormCounter() => _formCounter = 0;

    /// <summary>
    /// Caches form tag positions to avoid recalculating on every render.
    /// </summary>
    public static void SetFormText(string text)
    {
        if (_lastText != text)
        {
            _formPositions.Clear();
            _lastText = text;
            var pos = 0;
            var index = 0;
            while ((pos = text.IndexOf("[form]", pos)) != -1)
            {
                _formPositions[pos.ToString()] = index++;
                pos += 6;
            }
        }
    }

    public void PushDrawContext(MarkupNode node, MarkupDrawingContext context) { }
    public void PopDrawContext(MarkupNode node, MarkupDrawingContext context) { }
    public string TextBefore(MarkupNode node) => "";
    public string TextAfter(MarkupNode node) => "";

    /// <summary>
    /// Creates a clickable button to replace the [form] tag.
    /// </summary>
    public bool TryCreateControl(MarkupNode node, [NotNullWhen(true)] out Control? control)
    {
        var btn = new Button
        {
            Text = Loc.GetString("paper-form-fill-button"),
            MinSize = new Vector2(32, FontLineHeight + 2),
            MaxSize = new Vector2(32, FontLineHeight + 2),
            Margin = new Thickness(1, 0, 1, 0),
            StyleClasses = { "ButtonSquare" },
            TextAlign = Label.AlignMode.Center
        };

        var formIndex = GetFormIndex(node);
        btn.Name = $"form_{formIndex}";

        btn.OnPressed += _ =>
        {
            // Find the PaperWindow parent
            var parent = btn.Parent;
            while (parent != null && parent is not PaperWindow)
                parent = parent.Parent;

            if (parent is PaperWindow paperWindow)
            {
                // Use the handler-assigned index, so fields can be filled in any order
                // instead of always targeting the first unfilled one.
                if (PaperWindow.TryGetTagIndex(btn.Name, "form_", out var formIndex))
                    paperWindow.OpenFormDialog(formIndex);
            }
        };

        control = btn;
        return true;
    }
}
