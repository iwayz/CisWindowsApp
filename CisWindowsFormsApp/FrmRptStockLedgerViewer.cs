using Microsoft.Reporting.WinForms;
using System;
using System.Collections.Generic;
using System.Drawing.Printing;
using System.Windows.Forms;

namespace CisWindowsFormsApp
{
    public partial class FrmRptStockLedgerViewer : Form
    {
        public List<StockLedgerReportRow> ReportData { get; set; }
        public DateTime PrintDate { get; set; }
        public int Year { get; set; }
        public string ProductInfo { get; set; }

        public FrmRptStockLedgerViewer()
        {
            InitializeComponent();
        }

        private void FrmRptStockLedgerViewer_Load(object sender, EventArgs e)
        {
            var rds = new ReportDataSource("DataSetStockLedger", ReportData);
            reportViewer.LocalReport.DataSources.Clear();
            reportViewer.LocalReport.DataSources.Add(rds);

            reportViewer.LocalReport.SetParameters(new ReportParameter("CompName", Properties.Settings.Default.CompName));
            reportViewer.LocalReport.SetParameters(new ReportParameter("PrintDate", PrintDate.ToString("dd/MM/yyyy HH:mm")));
            reportViewer.LocalReport.SetParameters(new ReportParameter("Year", Year.ToString()));
            reportViewer.LocalReport.SetParameters(new ReportParameter("ProductInfo", ProductInfo));

            reportViewer.SetDisplayMode(DisplayMode.PrintLayout);
            reportViewer.ZoomMode = ZoomMode.PageWidth;
            reportViewer.ShowExportButton = true;
            ReportPageHelper.ApplyA4Landscape(reportViewer);
            reportViewer.RefreshReport();
        }
    }
}
