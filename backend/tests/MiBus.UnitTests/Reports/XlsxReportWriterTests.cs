using System.Globalization;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;
using MiBus.Application.Alerts;
using MiBus.Application.Reports;
using MiBus.Domain;
using MiBus.Infrastructure.Reports;

namespace MiBus.UnitTests.Reports;

public sealed class XlsxReportWriterTests
{
    [Fact]
    public void InvalidXmlCharacters_AreRemovedFromTheText()
    {
        var report = new OperationsReportResponse(
            new DateOnly(2026, 12, 16),
            new DateOnly(2026, 12, 17),
            null,
            null,
            DateTimeOffset.Parse("2026-12-17T15:30:00Z", CultureInfo.InvariantCulture),
            new OperationsTotalsResponse(0, 0, 0, 0, 0, 0, 0, 0, new TripMinutesByDirection(null, null), null, new AlertTypeCounts(0, 0, 0)),
            [],
            [],
            [],
            [new DriverOperationsResponse(Guid.NewGuid(), "Ana\u0001 Rojas \U0001F68C\uFFFE", [], 0, 0, 0, 0, 0, 1)]);

        var bytes = new XlsxReportWriter().Write(report);

        using var document = SpreadsheetDocument.Open(new MemoryStream(bytes), isEditable: false);
        var workbook = document.WorkbookPart!;
        var sheets = workbook.Workbook!.Sheets!.Elements<Sheet>().ToList();
        Assert.Equal("Ana Rojas \U0001F68C", Rows(workbook, sheets[4])[1][0].Text);
        Assert.Equal("sin cambios", XlsxReportWriter.XmlSafe("sin cambios"));
    }

    [Fact]
    public void TheWorkbook_HasTheFiveSheets_WithNumericCellsAndLaPazDates()
    {
        var lineId = Guid.NewGuid();
        var report = new OperationsReportResponse(
            new DateOnly(2026, 12, 16),
            new DateOnly(2026, 12, 17),
            lineId,
            "105",
            DateTimeOffset.Parse("2026-12-17T15:30:00Z", CultureInfo.InvariantCulture),
            new OperationsTotalsResponse(7, 1, 2, 390, 31.5, 3, 2, 2, new TripMinutesByDirection(52.5, null), 12.5, new AlertTypeCounts(2, 1, 0)),
            [new OperationsDayResponse(new DateOnly(2026, 12, 16), 4, 1, 210, 18.2, 2), new OperationsDayResponse(new DateOnly(2026, 12, 17), 3, 0, 180, 13.3, 1)],
            [new HeadwayResponse(lineId, "105", Direction.Inbound, HeadwayBands.All[0].ToResponse(), 12.5, 4)],
            [new BusOperationsResponse(Guid.NewGuid(), "12", "9001XYZ", "105", ["Ana Rojas", "Beto Paz"], 7, 1, 390, 31.5, 3)],
            [new DriverOperationsResponse(Guid.NewGuid(), "Ana Rojas", ["12"], 2, 4, 1, 210, 18.2, 2)]);

        var bytes = new XlsxReportWriter().Write(report);

        using var document = SpreadsheetDocument.Open(new MemoryStream(bytes), isEditable: false);
        var workbook = document.WorkbookPart!;
        var sheets = workbook.Workbook!.Sheets!.Elements<Sheet>().ToList();
        Assert.Equal(["Resumen", "Por día", "Frecuencia", "Por bus", "Por chofer"], sheets.Select(s => s.Name!.Value));

        var summary = Rows(workbook, sheets[0]);
        Assert.Equal("Reporte de operación", summary[0][0].Text);
        Assert.Equal(("Línea", "105"), (summary[1][0].Text, summary[1][1].Text));
        Assert.Equal(new DateOnly(2026, 12, 16).DayNumber - new DateOnly(1899, 12, 30).DayNumber, summary[2][1].Number);
        Assert.Equal("17/12/2026 11:30", summary[4][1].Text);
        Assert.Equal(("Vueltas completas", 7.0), (summary[7][0].Text, summary[7][1].Number));
        Assert.Equal(("Horas en ruta", 6.5), (summary[10][0].Text, summary[10][1].Number));
        Assert.Single(summary.Single(row => row.Count > 0 && row[0].Text == "Tiempo promedio de vuelta, vuelta (min)"));

        var days = Rows(workbook, sheets[1]);
        Assert.Equal(["Fecha", "Vueltas completas", "Vueltas incompletas", "Horas en ruta", "Kilómetros", "Alertas"], days[0].Select(c => c.Text));
        Assert.Equal([4.0, 1.0, 3.5, 18.2, 2.0], days[1].Skip(1).Select(c => c.Number!.Value));
        Assert.Equal(3, days.Count);

        var headways = Rows(workbook, sheets[2]);
        Assert.Equal(("105", "Vuelta", "Pico de la mañana (06:00–09:00)", 12.5, 4.0), (
            headways[1][0].Text, headways[1][1].Text, headways[1][2].Text, headways[1][3].Number, headways[1][4].Number));

        var buses = Rows(workbook, sheets[3]);
        Assert.Equal(("12", "Ana Rojas, Beto Paz", 31.5, 3.0), (buses[1][0].Text, buses[1][3].Text, buses[1][7].Number, buses[1][8].Number));

        var drivers = Rows(workbook, sheets[4]);
        Assert.Equal(("Ana Rojas", "12", 2.0), (drivers[1][0].Text, drivers[1][1].Text, drivers[1][2].Number));
    }

    private static List<List<(string? Text, double? Number)>> Rows(WorkbookPart workbook, Sheet sheet)
    {
        var part = (WorksheetPart)workbook.GetPartById(sheet.Id!.Value!);
        return [.. part.Worksheet!.GetFirstChild<SheetData>()!.Elements<Row>().Select(row => row.Elements<Cell>().Select(Read).ToList())];
    }

    private static (string? Text, double? Number) Read(Cell cell) =>
        cell.DataType?.Value == CellValues.InlineString
            ? (cell.InlineString!.Text!.Text, null)
            : (null, cell.CellValue is null ? null : double.Parse(cell.CellValue.Text, CultureInfo.InvariantCulture));
}
