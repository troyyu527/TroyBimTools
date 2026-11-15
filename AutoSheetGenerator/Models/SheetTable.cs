namespace AutoSheetGenerator.Models;

/// <summary>A sheet list as read from a file: its header texts and the rows below them, as text.</summary>
public sealed record SheetTable(IReadOnlyList<string> Headers, IReadOnlyList<SheetTableRow> Rows);

/// <summary>One row of the list: its row number in the file (for messages) and a cell per header.</summary>
public sealed record SheetTableRow(int RowNumber, IReadOnlyList<string> Cells)
{
    public string Cell(int column) => column >= 0 && column < Cells.Count ? Cells[column].Trim() : "";
}
