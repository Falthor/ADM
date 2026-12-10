using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using Adm.App.ViewModels;
using Adm.Core.Localization;

namespace Adm.App.Views;

/// <summary>"Importer" tab (see <see cref="ImportTabViewModel"/>). Code-behind only for the stepper, drag and drop and the password box.</summary>
public partial class ImportView : UserControl
{
    private ImportTabViewModel? _vm;

    public ImportView()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
    }

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (_vm is not null)
        {
            _vm.PropertyChanged -= OnViewModelChanged;
        }

        _vm = DataContext as ImportTabViewModel;
        if (_vm is not null)
        {
            _vm.PropertyChanged += OnViewModelChanged;
            ExportPasswordBox.Password = _vm.ExportPassword;
        }

        BuildStepper();
    }

    private void OnViewModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ImportTabViewModel.Step))
        {
            BuildStepper();
            if (_vm is { IsStep1: true })
            {
                ExportPasswordBox.Password = string.Empty;
            }
        }
    }

    /// <summary>1 Format et fichier — 2 Aperçu et options — 3 Terminé, as in the mockup.</summary>
    private void BuildStepper()
    {
        Stepper.Children.Clear();
        var current = _vm?.Step ?? 1;
        string[] names = { Loc.T("Import_Step1"), Loc.T("Import_Step2"), Loc.T("Import_Step3") };
        for (var i = 1; i <= names.Length; i++)
        {
            var done = i <= current;
            var circle = new Border
            {
                Width = 22,
                Height = 22,
                CornerRadius = new CornerRadius(11),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 8, 0),
                BorderThickness = new Thickness(done ? 0 : 1.5),
                Child = new TextBlock
                {
                    Text = i.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    FontSize = 12,
                    FontWeight = FontWeights.Bold,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                },
            };
            if (done)
            {
                circle.SetResourceReference(Border.BackgroundProperty, "Accent");
                ((TextBlock)circle.Child).SetResourceReference(TextBlock.ForegroundProperty, "AccentFg");
            }
            else
            {
                circle.SetResourceReference(Border.BorderBrushProperty, "TextMuted");
                ((TextBlock)circle.Child).SetResourceReference(TextBlock.ForegroundProperty, "TextMuted");
            }

            var label = new TextBlock
            {
                Text = names[i - 1],
                VerticalAlignment = VerticalAlignment.Center,
                FontWeight = i == current ? FontWeights.SemiBold : FontWeights.Normal,
            };
            var brush = i == current ? "Text" : "TextMuted";
            if (done && i != current)
            {
                brush = "TextSoft";
            }

            label.SetResourceReference(TextBlock.ForegroundProperty, brush);

            Stepper.Children.Add(circle);
            Stepper.Children.Add(label);
            if (i < names.Length)
            {
                var line = new Rectangle { Width = 40, Height = 1, Margin = new Thickness(10, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center };
                line.SetResourceReference(Shape.FillProperty, "CardBorder");
                Stepper.Children.Add(line);
            }
        }
    }

    private void OnDragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private void OnDrop(object sender, DragEventArgs e)
    {
        if (e.Data.GetData(DataFormats.FileDrop) is string[] files && files.Length > 0)
        {
            _vm?.UseFiles(files);
        }
    }

    private void OnExportPasswordChanged(object sender, RoutedEventArgs e)
    {
        if (_vm is not null)
        {
            _vm.ExportPassword = ExportPasswordBox.Password;
        }
    }
}
