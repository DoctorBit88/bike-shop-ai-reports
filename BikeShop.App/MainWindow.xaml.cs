using DevExpress.AIIntegration.Blazor.Chat;
using DevExpress.Xpf.Core;

namespace BikeShop.App;

public partial class MainWindow : ThemedWindow
{
    public MainWindow()
    {
        InitializeComponent();
        Chat.EmptyStateText = "Describe the report you need, then refine it in your own words.";
        foreach (var example in ReportsViewModel.Examples)
        {
            Chat.PromptSuggestions.Add(new Suggestion(example));
        }
    }

    /// <summary>A plain class: setting the parameters of a Blazor component from code raises BL0005.</summary>
    private sealed class Suggestion(string prompt) : IPromptSuggestion
    {
        public string Title { get; set; } = prompt;
        public string Text { get; set; } = "";
        public string PromptMessage { get; set; } = prompt;
        public bool SendOnClick { get; set; } = true;
    }
}
