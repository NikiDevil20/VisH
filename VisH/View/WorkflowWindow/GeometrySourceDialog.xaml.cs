using System.Windows;
using VisH.ViewModel;

namespace VisH.View.WorkflowWindow;

public partial class GeometrySourceDialog : Window
{
    public GeometrySourceDialog()
    {
        InitializeComponent();
    }

    public WorkflowGeometrySource SelectedSource { get; private set; }

    private void SelectSmiles_Click(object sender, RoutedEventArgs e)
    {
        SelectedSource = WorkflowGeometrySource.Smiles;
        DialogResult = true;
    }

    private void SelectJobId_Click(object sender, RoutedEventArgs e)
    {
        SelectedSource = WorkflowGeometrySource.JobId;
        DialogResult = true;
    }
}
