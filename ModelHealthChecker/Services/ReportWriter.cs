using System.IO;
using ModelHealthChecker.Engine.Models;

namespace ModelHealthChecker.Services;

/// <summary>
/// Writes a scan in the format the chosen file name asks for: .json is the engine's ScanResult (what BIM
/// Health Cloud imports as a desktop scan), anything else the .xlsx report.
/// </summary>
public sealed class ReportWriter : IReportWriter
{
    /// <summary>The save dialog's choices, in the order they are offered.</summary>
    public const string SaveFilter = "Excel workbook (*.xlsx)|*.xlsx|Scan result for BIM Health Cloud (*.json)|*.json";

    private readonly IReportWriter _excel;

    public ReportWriter(IReportWriter? excel = null)
    {
        _excel = excel ?? new ExcelReportWriter();
    }

    public void Write(ScanResult scan, string path)
    {
        if (string.Equals(Path.GetExtension(path), ".json", StringComparison.OrdinalIgnoreCase))
        {
            File.WriteAllText(path, ScanResultJson.Serialize(scan));
        }
        else
        {
            _excel.Write(scan, path);
        }
    }
}
