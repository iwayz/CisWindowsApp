using Microsoft.Reporting.WinForms;
using System.Drawing.Printing;

namespace CisWindowsFormsApp
{
    public static class ReportPageHelper
    {
        // A4 landscape with the standard A4 paper kind, so the Page Setup dialog
        // recognises it (a custom-named paper falls back to Letter).
        public static void ApplyA4Landscape(ReportViewer viewer)
        {
            viewer.SetPageSettings(new PageSettings
            {
                Landscape = true,
                PaperSize = new PaperSize("A4", 827, 1169) { RawKind = (int)PaperKind.A4 },
                Margins = new Margins(30, 30, 30, 30)
            });
        }
    }
}
