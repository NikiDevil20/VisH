using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using System.Text.Json;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;
using VisH.Model;
using VisH.Model.GeneralUtils;
using VisH.Model.WPFDisplayObjects;
using VisH.ViewModel;
using ScottPlot;

namespace VisH.View.UserControls.MainWindow;

public partial class Overview : UserControl
{
    private static readonly string WebView2UserDataFolder = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "VisH",
        "WebView2");

    private WebView2? _moleculeViewer;
    private Task? _moleculeViewerInitializationTask;
    private long _moleculeViewerRequestId;
    private long _pendingMoleculeViewerRequestId;
    private string? _pendingMoleculeViewerPayload;
    
    public Overview()
    {
        InitializeComponent();
        Loaded += (_, _) => Dispatcher.BeginInvoke(
            UpdateSpectrumPlot,
            DispatcherPriority.Loaded);
        DataContextChanged += (_, _) => Dispatcher.BeginInvoke(
            UpdateSpectrumPlot,
            DispatcherPriority.DataBind);

        // PythonBridge pythonBridge = new PythonBridge();
        // LogFileAnalyzer logFileAnalyzer = new LogFileAnalyzer(pythonBridge);
        //
        // DataContext = new OverviewViewModel(logFileAnalyzer);
        
    }
    
    private void TreeView_SelectedItemChanged(object sender, RoutedPropertyChangedEventArgs<object> e)
    {
        var viewModel = DataContext as OverviewViewModel;
        if (viewModel is null)
        {
            return;
        }

        viewModel.SelectedNode = e.NewValue as TreeNode;
        MoleculeViewerOrbitalMode.SelectedValue = viewModel.MoleculeViewerOrbitalMode;
        UpdateSpectrumPlot();
        var requestId = ++_moleculeViewerRequestId;
        if (viewModel.IsMoleculeViewerVisible &&
            !string.IsNullOrWhiteSpace(viewModel.MoleculeViewerPayloadJson))
        {
            _ = UpdateMoleculeViewerAsync(
                viewModel,
                requestId,
                viewModel.MoleculeViewerPayloadJson);
        }
        else
        {
            _pendingMoleculeViewerPayload = null;
            _ = ClearMoleculeViewerAsync();
        }
    }

    private async Task UpdateMoleculeViewerAsync(
        OverviewViewModel viewModel,
        long requestId,
        string payload)
    {
        if (!IsCurrentMoleculeViewerRequest(viewModel, requestId, payload))
        {
            return;
        }

        try
        {
            _pendingMoleculeViewerPayload = payload;
            _pendingMoleculeViewerRequestId = requestId;
            var moleculeViewer = _moleculeViewer ??= CreateMoleculeViewer();
            await EnsureMoleculeViewerInitializedAsync(moleculeViewer);
            if (!IsCurrentMoleculeViewerRequest(viewModel, requestId, payload))
            {
                return;
            }

            moleculeViewer.CoreWebView2.SetVirtualHostNameToFolderMapping(
                "app.local",
                AppContext.BaseDirectory,
                CoreWebView2HostResourceAccessKind.Allow);
            moleculeViewer.CoreWebView2.SetVirtualHostNameToFolderMapping(
                "molecule.local",
                Config.Load().LocalRechnungenPath,
                CoreWebView2HostResourceAccessKind.Allow);
            moleculeViewer.NavigationCompleted -= MoleculeViewerOnNavigationCompleted;
            moleculeViewer.NavigationCompleted += MoleculeViewerOnNavigationCompleted;
            moleculeViewer.CoreWebView2.Navigate("https://app.local/WebView/MoleculeViewer.html");
        }
        catch (Exception exception)
        {
            if (IsCurrentMoleculeViewerRequest(viewModel, requestId, payload))
            {
                viewModel.SetMoleculeViewerError(
                    $"Molekülansicht konnte nicht initialisiert werden: {exception.Message}");
            }
        }
    }

    private async Task EnsureMoleculeViewerInitializedAsync(WebView2 moleculeViewer)
    {
        _moleculeViewerInitializationTask ??= InitializeMoleculeViewerAsync(moleculeViewer);
        try
        {
            await _moleculeViewerInitializationTask;
        }
        catch
        {
            _moleculeViewerInitializationTask = null;
            throw;
        }
    }

    private static async Task InitializeMoleculeViewerAsync(WebView2 moleculeViewer)
    {
        Directory.CreateDirectory(WebView2UserDataFolder);
        if (moleculeViewer.CoreWebView2 is null)
        {
            var environment = await CoreWebView2Environment.CreateAsync(
                userDataFolder: WebView2UserDataFolder);
            await moleculeViewer.EnsureCoreWebView2Async(environment);
        }

        if (moleculeViewer.CoreWebView2 is null)
        {
            throw new InvalidOperationException("WebView2 wurde nicht initialisiert.");
        }
    }

    private async void MoleculeViewerOnNavigationCompleted(
        object? sender,
        CoreWebView2NavigationCompletedEventArgs e)
    {
        if (DataContext is not OverviewViewModel viewModel ||
            !viewModel.IsMoleculeViewerVisible ||
            string.IsNullOrWhiteSpace(_pendingMoleculeViewerPayload) ||
            _pendingMoleculeViewerRequestId != _moleculeViewerRequestId)
        {
            return;
        }

        if (!e.IsSuccess)
        {
            viewModel.SetMoleculeViewerError(
                $"Molekülansicht konnte nicht geladen werden: {e.WebErrorStatus}.");
            return;
        }

        var payload = JsonSerializer.Serialize(_pendingMoleculeViewerPayload);
        if (_moleculeViewer is null)
        {
            return;
        }

        try
        {
            if (!string.Equals(
                    viewModel.MoleculeViewerPayloadJson,
                    _pendingMoleculeViewerPayload,
                    StringComparison.Ordinal))
            {
                return;
            }

            var result = await _moleculeViewer.ExecuteScriptAsync(
                $"(() => {{ try {{ setMoleculeData(JSON.parse({payload})); return ''; }} " +
                $"catch (error) {{ return String(error); }} }})()");
            if (!string.IsNullOrWhiteSpace(result) && result != "\"\"")
            {
                viewModel.SetMoleculeViewerError(
                    $"Molekülansicht konnte nicht initialisiert werden: {result.Trim('"')}.");
            }
        }
        catch (Exception exception)
        {
            viewModel.SetMoleculeViewerError(
                $"Molekülansicht konnte nicht aktualisiert werden: {exception.Message}");
        }
    }

    private async Task ClearMoleculeViewerAsync()
    {
        if (_moleculeViewer?.CoreWebView2 is null)
        {
            return;
        }

        try
        {
            await _moleculeViewer.ExecuteScriptAsync("window.clearMoleculeData?.();");
        }
        catch
        {
            // A hidden viewer must not affect the active TimeDependent view.
        }
    }

    private async void MoleculeViewerOrbitalMode_SelectionChanged(
        object sender,
        SelectionChangedEventArgs e)
    {
        if (DataContext is not OverviewViewModel viewModel ||
            !viewModel.IsMoleculeViewerVisible ||
            MoleculeViewerOrbitalMode.SelectedValue is not string mode ||
            _moleculeViewer?.CoreWebView2 is null)
        {
            return;
        }

        try
        {
            await _moleculeViewer.ExecuteScriptAsync(
                $"setDisplayMode({JsonSerializer.Serialize(mode)});");
        }
        catch (Exception exception)
        {
            viewModel.SetMoleculeViewerError(
                $"Anzeigemodus konnte nicht angewendet werden: {exception.Message}");
        }
    }

    private bool IsCurrentMoleculeViewerRequest(
        OverviewViewModel viewModel,
        long requestId,
        string payload) =>
        requestId == _moleculeViewerRequestId &&
        ReferenceEquals(DataContext, viewModel) &&
        viewModel.IsMoleculeViewerVisible &&
        string.Equals(viewModel.MoleculeViewerPayloadJson, payload, StringComparison.Ordinal);

    private WebView2 CreateMoleculeViewer()
    {
        Directory.CreateDirectory(WebView2UserDataFolder);
        var viewer = new WebView2
        {
            CreationProperties = new CoreWebView2CreationProperties
            {
                UserDataFolder = WebView2UserDataFolder
            }
        };
        MoleculeViewerHost.Content = viewer;
        return viewer;
    }

    private void UpdateSpectrumPlot()
    {
        var viewModel = DataContext as OverviewViewModel;
        SpectrumPlot.Plot.Clear();
        if (viewModel is null || !viewModel.IsSpectrumVisible)
        {
            SpectrumPlot.Refresh();
            return;
        }

        var scatter = SpectrumPlot.Plot.Add.Scatter(viewModel.SpectrumWavelengths, viewModel.SpectrumIntensities);
        scatter.MarkerSize = 0;
        scatter.LineWidth = 2;
        
        SpectrumPlot.Plot.Title(viewModel.SpectrumType);
        SpectrumPlot.Plot.XLabel("Wavelength / nm");
        SpectrumPlot.Plot.YLabel("Intensity / L mol⁻¹ cm⁻¹");
        var maximumIntensity = viewModel.SpectrumIntensities.Max();
        if (double.IsNaN(maximumIntensity) || double.IsInfinity(maximumIntensity) || maximumIntensity <= 0)
        {
            maximumIntensity = 1;
        }

        SpectrumPlot.Plot.Axes.SetLimits(
            viewModel.SpectrumWavelengths.Min(),
            viewModel.SpectrumWavelengths.Max(),
            0,
            maximumIntensity * 1.05);
        SpectrumPlot.Refresh();
    }
    
}
