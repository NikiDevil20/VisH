using System.IO;
using VisH.Model;
using VisH.Model.GeneralUtils;
using VisH.Model.GeneralUtils.FileHandling;
using VisH.Model.GeneralUtils.Hilbert;
using VisH.Model.PostRun;
using VisH.Model.Workflow;

namespace VisH.ViewModel;

public class MainWindowViewModel
{
    public StatusBarViewModel StatusViewModel { get; }
    public OverviewViewModel OverviewViewModel { get; }
    public MenuBarViewModel MenuBarViewModel { get; }
    public DownloadManager DownloadManager { get; }
    
    public FileHandler FileHandler { get; set; }

    public MainWindowViewModel(SshService sshService)
    {
        var fileTransferService = new FileTransferService();
        var jobManager = new JobManager(sshService, fileTransferService);
        var jobStarter = new JobStarter(sshService, fileTransferService);
        
        
        FileHandler = new FileHandler(sshService, fileTransferService, jobStarter, jobManager);
        PythonBridge pythonBridge = new PythonBridge();
        LogFileAnalyzer logFileAnalyzer = new LogFileAnalyzer(pythonBridge);
        
        var jobFinder = new JobFinder(sshService, jobManager);
        var workflowRuntime = new GaussianWorkflowRuntime(
            FileHandler,
            sshService,
            jobManager,
            Path.Combine(Config.UserDataDirectory, "Workflows"));
        var workflowPlanBuilders = new WorkflowPlanBuilderRegistry(
            [
                new FluorescenceWorkflowPlanBuilder(),
                new ElectronAffinityWorkflowPlanBuilder()
            ]);
        var workflowExecutionService = new WorkflowExecutionService(
            workflowRuntime,
            workflowPlanBuilders);
        FileHandler.ClusterChanged += workflowExecutionService.RefreshActive;
        StatusViewModel = new StatusBarViewModel(
            FileHandler,
            jobManager,
            jobFinder,
            sshService,
            workflowExecutionService);
        
        OverviewViewModel = new OverviewViewModel(logFileAnalyzer, FileHandler, sshService, jobManager);
        
        MenuBarViewModel = new MenuBarViewModel(
            FileHandler,
            sshService,
            jobFinder,
            workflowExecutionService);
        
        DownloadManager = FileHandler.DownloadManager;
        
    }
}
