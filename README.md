# Bike Shop Reports

A WPF application where the user describes a report in a chat and gets an XtraReport. The model never builds a layout and never sees the rows: it fills in a definition, which the code checks and turns into a report. The shop and its data are invented.

![Chat on the left, report preview on the right](images/window.png)

| Project | Content |
|---|---|
| `BikeShop.Reporting` | Catalog, definition, validation, report builder, session, question log. No WPF. |
| `BikeShop.App` | WPF window: DevExpress AI chat on the left, report preview on the right. |
| `BikeShop.Checks` | Runs the whole path with a scripted client: no key, no cost. |

## Requirements

Windows 10 version 2004 or later, .NET 10, WebView2 runtime, DevExpress 26.2.3 (a license, or the trial).

## Run

```powershell
dotnet run --project BikeShop.Checks
dotnet run --project BikeShop.App -- --demo   # prepared answers, no model
dotnet run --project BikeShop.App             # Azure OpenAI
```

Without `--demo` the application reads `AZURE_OPENAI_ENDPOINT`, `AZURE_OPENAI_API_KEY` and `AZURE_OPENAI_DEPLOYMENT` from the environment. Calls to the model are billed to you.

## What the model receives

- Always: names, types and descriptions of the published fields, and the conversation.
- On request: the distinct values of the fields marked `ShareValues`.
- Never: rows, the values of the other fields, or properties without `[ReportField]`.

Saved reports and the question log are in `%LOCALAPPDATA%\BikeShopReports`. The log contains the users' questions: tell them.

## License

The code of this sample is under the [MIT license](LICENSE). The DevExpress packages it uses are not included and have their own license.
