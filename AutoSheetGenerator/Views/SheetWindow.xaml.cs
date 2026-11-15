using System.Windows;
using AutoSheetGenerator.ViewModels;

namespace AutoSheetGenerator.Views;

/// <summary>The modeless Auto-Sheet Generator window; all logic is in SheetViewModel.</summary>
public partial class SheetWindow : Window
{
    public SheetWindow()
    {
        InitializeComponent();
        // Revit's preview control holds model resources: release it with the window.
        Closed += (_, _) => (DataContext as SheetViewModel)?.ClosePreview();
    }
}
