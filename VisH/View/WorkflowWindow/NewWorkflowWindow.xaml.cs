using System.Windows;
using VisH.Model.Workflow;
using VisH.Model.PostRun;
using VisH.ViewModel;

namespace VisH.View.WorkflowWindow;

public partial class NewWorkflowWindow : Window
{
    public WorkflowLaunchRequest? LaunchRequest { get; private set; }

    public NewWorkflowWindow(JobFinder? jobFinder = null)
    {
        InitializeComponent();
        var viewModel = new WorkflowViewmodel(jobFinder);
        DataContext = viewModel;
        viewModel.StartRequested += () =>
        {
            try
            {
                LaunchRequest = viewModel.CreateLaunchRequest();
                DialogResult = true;
            }
            catch (Exception exception) when (
                exception is ArgumentException or InvalidOperationException)
            {
                MessageBox.Show(
                    this,
                    exception.Message,
                    "Cannot start workflow",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
            }
        };
        viewModel.MoleculeSelection.GeometrySourceRequested += () =>
        {
            var dialog = new GeometrySourceDialog { Owner = this };
            return dialog.ShowDialog() == true
                ? dialog.SelectedSource
                : null;
        };
    }
}