using System.Globalization;
using System.Text;
using System.Xml;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;
using MiBus.Application.Common;
using MiBus.Application.Reports;
using MiBus.Domain;

namespace MiBus.Infrastructure.Reports;

internal sealed class XlsxReportWriter : IXlsxReportWriter
{
    public const string SummarySheet = "Resumen";
    public const string DaysSheet = "Por día";
    public const string HeadwaysSheet = "Frecuencia";
    public const string BusesSheet = "Por bus";
    public const string DriversSheet = "Por chofer";

    private const uint BoldStyle = 1;
    private const uint DateStyle = 2;
    private const uint DecimalStyle = 3;

    private static readonly DateOnly ExcelEpoch = new(1899, 12, 30);

    public byte[] Write(OperationsReportResponse report)
    {
        ArgumentNullException.ThrowIfNull(report);
        using var stream = new MemoryStream();
        using (var document = SpreadsheetDocument.Create(stream, SpreadsheetDocumentType.Workbook))
        {
            var workbook = document.AddWorkbookPart();
            workbook.AddNewPart<WorkbookStylesPart>().Stylesheet = Styles();
            var sheets = new List<(string Name, string RelationshipId)>
            {
                AddSheet(workbook, SummarySheet, [34, 18], sheet => WriteSummary(sheet, report)),
                AddSheet(workbook, DaysSheet, [14, 18, 20, 16, 14, 10], sheet => WriteDays(sheet, report)),
                AddSheet(workbook, HeadwaysSheet, [10, 10, 34, 16, 12], sheet => WriteHeadways(sheet, report)),
                AddSheet(workbook, BusesSheet, [10, 12, 10, 40, 18, 20, 16, 14, 10], sheet => WriteBuses(sheet, report)),
                AddSheet(workbook, DriversSheet, [32, 24, 10, 18, 20, 16, 14, 10], sheet => WriteDrivers(sheet, report)),
            };

            using var writer = OpenXmlWriter.Create(workbook);
            writer.WriteStartElement(new Workbook());
            writer.WriteStartElement(new Sheets());
            uint sheetId = 1;
            foreach (var (name, relationshipId) in sheets)
            {
                writer.WriteElement(new Sheet { Name = name, SheetId = sheetId++, Id = relationshipId });
            }

            writer.WriteEndElement();
            writer.WriteEndElement();
        }

        return stream.ToArray();
    }

    private static void WriteSummary(SheetWriter sheet, OperationsReportResponse report)
    {
        var totals = report.Totals;
        sheet.WriteRow(ReportCell.Bold("Reporte de operación"));
        sheet.WriteRow(ReportCell.Text("Línea"), ReportCell.Text(report.LineCode ?? "Todas las líneas"));
        sheet.WriteRow(ReportCell.Text("Desde"), ReportCell.Date(report.From));
        sheet.WriteRow(ReportCell.Text("Hasta"), ReportCell.Date(report.To));
        sheet.WriteRow(
            ReportCell.Text("Generado (hora de La Paz)"),
            ReportCell.Text(BoliviaTime.ToLocal(report.GeneratedAt).ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture)));
        sheet.WriteRow();
        sheet.WriteRow(ReportCell.Bold("Indicador"), ReportCell.Bold("Valor"));
        sheet.WriteRow(ReportCell.Text("Vueltas completas"), ReportCell.Number(totals.CompletedTrips));
        sheet.WriteRow(ReportCell.Text("Vueltas incompletas"), ReportCell.Number(totals.IncompleteTrips));
        sheet.WriteRow(ReportCell.Text("Vueltas sin medir (en curso o recientes)"), ReportCell.Number(totals.UnmeasuredTrips));
        sheet.WriteRow(ReportCell.Text("Horas en ruta"), ReportCell.Decimal(Hours(totals.ServiceMinutes)));
        sheet.WriteRow(ReportCell.Text("Kilómetros recorridos"), ReportCell.Decimal(totals.DistanceKm));
        sheet.WriteRow(ReportCell.Text("Turnos"), ReportCell.Number(totals.Shifts));
        sheet.WriteRow(ReportCell.Text("Buses"), ReportCell.Number(totals.Buses));
        sheet.WriteRow(ReportCell.Text("Choferes"), ReportCell.Number(totals.Drivers));
        sheet.WriteRow(ReportCell.Text("Tiempo promedio de vuelta, ida (min)"), ReportCell.Optional(totals.AvgTripMinutes.Outbound));
        sheet.WriteRow(ReportCell.Text("Tiempo promedio de vuelta, vuelta (min)"), ReportCell.Optional(totals.AvgTripMinutes.Inbound));
        sheet.WriteRow(ReportCell.Text("Frecuencia mediana (min)"), ReportCell.Optional(totals.MedianHeadwayMinutes));
        sheet.WriteRow(ReportCell.Text("Alertas fuera de ruta"), ReportCell.Number(totals.Alerts.OffRoute));
        sheet.WriteRow(ReportCell.Text("Alertas detenido"), ReportCell.Number(totals.Alerts.Stopped));
        sheet.WriteRow(ReportCell.Text("Alertas sin señal"), ReportCell.Number(totals.Alerts.NoSignal));
    }

    private static void WriteDays(SheetWriter sheet, OperationsReportResponse report)
    {
        sheet.WriteRow(
            ReportCell.Bold("Fecha"),
            ReportCell.Bold("Vueltas completas"),
            ReportCell.Bold("Vueltas incompletas"),
            ReportCell.Bold("Horas en ruta"),
            ReportCell.Bold("Kilómetros"),
            ReportCell.Bold("Alertas"));
        foreach (var day in report.Days)
        {
            sheet.WriteRow(
                ReportCell.Date(day.Date),
                ReportCell.Number(day.CompletedTrips),
                ReportCell.Number(day.IncompleteTrips),
                ReportCell.Decimal(Hours(day.ServiceMinutes)),
                ReportCell.Decimal(day.DistanceKm),
                ReportCell.Number(day.Alerts));
        }
    }

    private static void WriteHeadways(SheetWriter sheet, OperationsReportResponse report)
    {
        sheet.WriteRow(ReportCell.Bold("Línea"), ReportCell.Bold("Sentido"), ReportCell.Bold("Franja"), ReportCell.Bold("Mediana (min)"), ReportCell.Bold("Muestras"));
        foreach (var headway in report.Headways)
        {
            sheet.WriteRow(
                ReportCell.Text(headway.LineCode),
                ReportCell.Text(headway.Direction == Direction.Outbound ? "Ida" : "Vuelta"),
                ReportCell.Text(headway.Band.Label),
                ReportCell.Decimal(headway.MedianMinutes),
                ReportCell.Number(headway.Samples));
        }
    }

    private static void WriteBuses(SheetWriter sheet, OperationsReportResponse report)
    {
        sheet.WriteRow(
            ReportCell.Bold("Interno"),
            ReportCell.Bold("Placa"),
            ReportCell.Bold("Línea"),
            ReportCell.Bold("Choferes"),
            ReportCell.Bold("Vueltas completas"),
            ReportCell.Bold("Vueltas incompletas"),
            ReportCell.Bold("Horas en ruta"),
            ReportCell.Bold("Kilómetros"),
            ReportCell.Bold("Alertas"));
        foreach (var bus in report.Buses)
        {
            sheet.WriteRow(
                ReportCell.Text(bus.InternalNumber),
                ReportCell.Text(bus.Plate),
                ReportCell.Text(bus.LineCode),
                ReportCell.Text(string.Join(", ", bus.Drivers)),
                ReportCell.Number(bus.CompletedTrips),
                ReportCell.Number(bus.IncompleteTrips),
                ReportCell.Decimal(Hours(bus.ServiceMinutes)),
                ReportCell.Decimal(bus.DistanceKm),
                ReportCell.Number(bus.Alerts));
        }
    }

    private static void WriteDrivers(SheetWriter sheet, OperationsReportResponse report)
    {
        sheet.WriteRow(
            ReportCell.Bold("Chofer"),
            ReportCell.Bold("Buses"),
            ReportCell.Bold("Turnos"),
            ReportCell.Bold("Vueltas completas"),
            ReportCell.Bold("Vueltas incompletas"),
            ReportCell.Bold("Horas en ruta"),
            ReportCell.Bold("Kilómetros"),
            ReportCell.Bold("Alertas"));
        foreach (var driver in report.Drivers)
        {
            sheet.WriteRow(
                ReportCell.Text(driver.FullName),
                ReportCell.Text(string.Join(", ", driver.Buses)),
                ReportCell.Number(driver.Shifts),
                ReportCell.Number(driver.CompletedTrips),
                ReportCell.Number(driver.IncompleteTrips),
                ReportCell.Decimal(Hours(driver.ServiceMinutes)),
                ReportCell.Decimal(driver.DistanceKm),
                ReportCell.Number(driver.Alerts));
        }
    }

    private static double Hours(int minutes) => Math.Round(minutes / 60.0, 1, MidpointRounding.AwayFromZero);

    private static (string Name, string RelationshipId) AddSheet(
        WorkbookPart workbook,
        string name,
        double[] widths,
        Action<SheetWriter> write)
    {
        var part = workbook.AddNewPart<WorksheetPart>();
        using (var writer = OpenXmlWriter.Create(part))
        {
            writer.WriteStartElement(new Worksheet());
            writer.WriteStartElement(new Columns());
            for (var index = 0; index < widths.Length; index++)
            {
                var column = (uint)(index + 1);
                writer.WriteElement(new Column { Min = column, Max = column, Width = widths[index], CustomWidth = true });
            }

            writer.WriteEndElement();
            writer.WriteStartElement(new SheetData());
            write(new SheetWriter(writer));
            writer.WriteEndElement();
            writer.WriteEndElement();
        }

        return (name, workbook.GetIdOfPart(part));
    }

    private static Stylesheet Styles() => new(
        new NumberingFormats(
            new NumberingFormat { NumberFormatId = 164, FormatCode = "dd/mm/yyyy" },
            new NumberingFormat { NumberFormatId = 165, FormatCode = "0.0" })
        { Count = 2 },
        new Fonts(
            new Font(new FontSize { Val = 11 }, new FontName { Val = "Calibri" }),
            new Font(new Bold(), new FontSize { Val = 11 }, new FontName { Val = "Calibri" }))
        { Count = 2 },
        new Fills(
            new Fill(new PatternFill { PatternType = PatternValues.None }),
            new Fill(new PatternFill { PatternType = PatternValues.Gray125 }))
        { Count = 2 },
        new Borders(new Border(new LeftBorder(), new RightBorder(), new TopBorder(), new BottomBorder(), new DiagonalBorder())) { Count = 1 },
        new CellStyleFormats(new CellFormat { NumberFormatId = 0, FontId = 0, FillId = 0, BorderId = 0 }) { Count = 1 },
        new CellFormats(
            new CellFormat { NumberFormatId = 0, FontId = 0, FillId = 0, BorderId = 0, FormatId = 0 },
            new CellFormat { NumberFormatId = 0, FontId = 1, FillId = 0, BorderId = 0, FormatId = 0, ApplyFont = true },
            new CellFormat { NumberFormatId = 164, FontId = 0, FillId = 0, BorderId = 0, FormatId = 0, ApplyNumberFormat = true },
            new CellFormat { NumberFormatId = 165, FontId = 0, FillId = 0, BorderId = 0, FormatId = 0, ApplyNumberFormat = true })
        { Count = 4 });

    internal static string XmlSafe(string text)
    {
        var builder = new StringBuilder(text.Length);
        for (var index = 0; index < text.Length; index++)
        {
            var current = text[index];
            if (char.IsHighSurrogate(current) && index + 1 < text.Length && char.IsLowSurrogate(text[index + 1]))
            {
                builder.Append(current).Append(text[index + 1]);
                index++;
            }
            else if (XmlConvert.IsXmlChar(current))
            {
                builder.Append(current);
            }
        }

        return builder.Length == text.Length ? text : builder.ToString();
    }

    private sealed class SheetWriter(OpenXmlWriter writer)
    {
        private uint _row;

        public void WriteRow(params ReportCell[] cells)
        {
            _row++;
            writer.WriteStartElement(new Row { RowIndex = _row });
            for (var index = 0; index < cells.Length; index++)
            {
                var reference = ColumnName(index) + _row.ToString(CultureInfo.InvariantCulture);
                var cell = cells[index];
                if (cell.TextValue is { } text)
                {
                    writer.WriteElement(new Cell(new InlineString(new Text(XmlSafe(text))))
                    {
                        CellReference = reference,
                        DataType = CellValues.InlineString,
                        StyleIndex = cell.Style,
                    });
                }
                else if (cell.NumberValue is { } value)
                {
                    writer.WriteElement(new Cell(new CellValue(value))
                    {
                        CellReference = reference,
                        StyleIndex = cell.Style,
                    });
                }
            }

            writer.WriteEndElement();
        }

        private static string ColumnName(int index) => ((char)('A' + index)).ToString();
    }

    private sealed record ReportCell(string? TextValue, double? NumberValue, uint? Style)
    {
        public static ReportCell Text(string value) => new(value, null, null);

        public static ReportCell Bold(string value) => new(value, null, BoldStyle);

        public static ReportCell Number(int value) => new(null, value, null);

        public static ReportCell Decimal(double value) => new(null, value, DecimalStyle);

        public static ReportCell Optional(double? value) => new(null, value, value is null ? null : DecimalStyle);

        public static ReportCell Date(DateOnly value) => new(null, value.DayNumber - ExcelEpoch.DayNumber, DateStyle);
    }
}
