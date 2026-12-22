using System.Collections.ObjectModel;
using System.IO;
using System.Windows.Threading;
using BikeShop.Reporting;
using DevExpress.Mvvm;
using DevExpress.XtraReports.UI;
using Microsoft.Extensions.AI;

namespace BikeShop.App;

public sealed class ReportsViewModel : ViewModelBase
{
    public static readonly string[] Examples =
    [
        "Bike sales by shop and category in the first half of 2026, with totals",
        "Workshop hours and number of repairs per mechanic",
        "Sales by frame colour",
    ];

    private static readonly string Folder = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "BikeShopReports");

    private readonly Dispatcher dispatcher = Dispatcher.CurrentDispatcher;
    private readonly ReportSession session;
    private ReportDefinition? definition;

    public ReportsViewModel(IChatClient model)
    {
        session = new ReportSession(ShopData.Catalog(), model, new QuestionLog(Path.Combine(Folder, "questions.jsonl")), ShowAsync);
        SaveCommand = new DelegateCommand(Save, () => definition is not null);
        OpenCommand = new AsyncCommand(OpenAsync, () => SelectedReport is not null);
        LoadSavedReports();
    }

    public IChatClient ChatClient => session.Client;

    public XtraReport? Report { get => GetValue<XtraReport?>(); private set => SetValue(value); }

    public string Status { get => GetValue<string>() ?? "Describe a report in the chat."; private set => SetValue(value); }

    public ObservableCollection<string> SavedReports { get; } = [];

    public string? SelectedReport { get => GetValue<string?>(); set => SetValue(value, () => OpenCommand.RaiseCanExecuteChanged()); }

    public DelegateCommand SaveCommand { get; }

    public AsyncCommand OpenCommand { get; }

    /// <summary>The tools run on a worker thread: the preview belongs to the UI thread.</summary>
    private async Task ShowAsync(ReadyReport ready) => await dispatcher.InvokeAsync(() =>
    {
        var previous = Report;
        ready.Report.CreateDocument(false);
        Report = ready.Report;
        previous?.Dispose();
        definition = ready.Definition;
        Status = $"{ready.Definition.Title} - {ready.Rows} rows";
        SaveCommand.RaiseCanExecuteChanged();
    });

    private static string FileOf(string name) => Path.Combine(Folder, name + ".json");

    private void LoadSavedReports()
    {
        SavedReports.Clear();
        if (Directory.Exists(Folder))
        {
            foreach (var file in Directory.GetFiles(Folder, "*.json").Order())
            {
                SavedReports.Add(Path.GetFileNameWithoutExtension(file));
            }
        }
    }

    private void Save()
    {
        var name = string.Concat(definition!.Title.Split(Path.GetInvalidFileNameChars())).Trim(' ', '.');
        name = name.Length == 0 ? "Report" : name;
        try
        {
            Directory.CreateDirectory(Folder);
            File.WriteAllText(FileOf(name), definition.ToJson());
            LoadSavedReports();
            SelectedReport = name;
            Status = $"Saved: {name}";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Status = $"Not saved: {ex.Message}";
        }
    }

    private async Task OpenAsync()
    {
        try
        {
            await session.OpenAsync(ReportDefinition.FromJson(File.ReadAllText(FileOf(SelectedReport!))));
        }
        catch (Exception ex)
        {
            Status = $"Not opened: {ex.Message}";
        }
    }
}
