using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Frostsill.Windows.Toys;

namespace Frostsill.Windows.Shell;

internal sealed class PlacedToysPanel : StackPanel
{
    private readonly ToyEngine toys;
    private bool subscribed;

    public PlacedToysPanel(ToyEngine toys)
    {
        this.toys = toys ?? throw new ArgumentNullException(nameof(toys));
        Orientation = Orientation.Vertical;
        AutomationProperties.SetName(this, "Placed toys");
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
        Rebuild();
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (!subscribed)
        {
            toys.Changed += OnToysChanged;
            subscribed = true;
        }
        Rebuild();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        if (!subscribed) return;
        toys.Changed -= OnToysChanged;
        subscribed = false;
    }

    private void OnToysChanged()
    {
        if (Dispatcher.HasShutdownStarted || Dispatcher.HasShutdownFinished) return;
        if (Dispatcher.CheckAccess())
        {
            if (subscribed) Rebuild();
        }
        else
        {
            _ = Dispatcher.BeginInvoke(() =>
            {
                if (subscribed) Rebuild();
            });
        }
    }

    private void Rebuild()
    {
        Children.Clear();
        var placed = toys.GetPlacedToys();
        if (placed.Count == 0)
        {
            var empty = Interface.Detail("No toys placed yet.");
            empty.Margin = new Thickness(0, 2, 0, 2);
            AutomationProperties.SetName(empty, "No toys placed yet");
            Children.Add(empty);
            return;
        }

        for (var i = 0; i < placed.Count; i++)
        {
            var toy = placed[i];
            Children.Add(CreateRow(toy));
        }
    }

    private Border CreateRow(PlacedToy toy)
    {
        var friendlyName = ToyCatalog.Get(toy.Kind).Name;
        var closest = ToyCatalog.ClosestScalePreset(toy.Scale);

        var row = new Grid();
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var label = new TextBlock
        {
            Text = friendlyName,
            FontSize = 13,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 8, 0),
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        label.SetResourceReference(TextBlock.ForegroundProperty, AppTheme.TextPrimaryKey);
        AutomationProperties.SetName(label, friendlyName);
        Grid.SetColumn(label, 0);
        row.Children.Add(label);

        var actions = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            VerticalAlignment = VerticalAlignment.Center
        };
        actions.Children.Add(CreateScaleButton("Small", ToyCatalog.SmallScale, closest == ToyCatalog.SmallScale, toy.Id, friendlyName));
        actions.Children.Add(CreateScaleButton("Medium", ToyCatalog.MediumScale, closest == ToyCatalog.MediumScale, toy.Id, friendlyName));
        actions.Children.Add(CreateScaleButton("Large", ToyCatalog.LargeScale, closest == ToyCatalog.LargeScale, toy.Id, friendlyName));

        var remove = new Button
        {
            Content = "Remove",
            Padding = new Thickness(9, 3, 9, 3),
            MinHeight = 26,
            Margin = new Thickness(6, 0, 0, 0),
            FontSize = 12,
            ToolTip = $"Remove {friendlyName}"
        };
        AutomationProperties.SetName(remove, $"Remove {friendlyName}");
        remove.Click += (_, _) => toys.Remove(toy.Id);
        actions.Children.Add(remove);

        Grid.SetColumn(actions, 1);
        row.Children.Add(actions);

        var card = new Border
        {
            CornerRadius = new CornerRadius(6),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(10, 6, 8, 6),
            Margin = new Thickness(0, 0, 0, 6),
            Child = row
        };
        card.SetResourceReference(Border.BackgroundProperty, AppTheme.SurfaceSubtleKey);
        card.SetResourceReference(Border.BorderBrushProperty, AppTheme.BorderKey);
        return card;
    }

    private Button CreateScaleButton(string label, float scaleValue, bool isSelected, Guid toyId, string friendlyName)
    {
        var button = new Button
        {
            Content = label,
            Padding = new Thickness(8, 3, 8, 3),
            MinHeight = 26,
            Margin = new Thickness(0, 0, 4, 0),
            FontSize = 12,
            FontWeight = isSelected ? FontWeights.SemiBold : FontWeights.Normal,
            ToolTip = isSelected ? $"{label} size (selected)" : $"Set {friendlyName} to {label} size"
        };
        if (isSelected)
        {
            button.SetResourceReference(Control.BackgroundProperty, AppTheme.SelectionBackgroundKey);
            button.SetResourceReference(Control.BorderBrushProperty, AppTheme.SelectionBorderKey);
            button.SetResourceReference(Control.ForegroundProperty, AppTheme.SelectionTextKey);
        }
        AutomationProperties.SetName(button, $"{label} size for {friendlyName}{(isSelected ? ", selected" : string.Empty)}");
        button.Click += (_, _) => toys.SetScale(toyId, scaleValue);
        return button;
    }
}
