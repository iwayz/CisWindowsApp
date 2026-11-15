using Microsoft.Reporting.WinForms;
using System;
using System.Collections.Generic;
using System.Drawing.Printing;
using System.Windows.Forms;

namespace CisWindowsFormsApp
{
    public partial class FrmRptStockMutationViewer : Form
    {
        public List<StockMutationReportRow> ReportData { get; set; }
        public DateTime PrintDate { get; set; }
        public DateTime DateFrom { get; set; }
        public DateTime DateTo { get; set; }
        public string SearchFilter { get; set; }

        public FrmRptStockMutationViewer()
        {
            InitializeComponent();
        }

        private void FrmRptStockMutationViewer_Load(object sender, EventArgs e)
        {
            var rds = new ReportDataSource("DataSetStockMutation", ReportData);
            reportViewer.LocalReport.DataSources.Clear();
            reportViewer.LocalReport.DataSources.Add(rds);

            var period = $"{DateFrom:dd/MM/yyyy} s/d {DateTo:dd/MM/yyyy}";
            var filterInfo = string.IsNullOrEmpty(SearchFilter) ? "Semua Barang" : $"Barang: {SearchFilter}";

            reportViewer.LocalReport.SetParameters(new ReportParameter("CompName", Properties.Settings.Default.CompName));
            reportViewer.LocalReport.SetParameters(new ReportParameter("PrintDate", PrintDate.ToString("dd/MM/yyyy HH:mm")));
            reportViewer.LocalReport.SetParameters(new ReportParameter("Period", period));
            reportViewer.LocalReport.SetParameters(new ReportParameter("FilterInfo", filterInfo));

            reportViewer.SetDisplayMode(DisplayMode.PrintLayout);
            reportViewer.ZoomMode = ZoomMode.PageWidth;
            reportViewer.ShowExportButton = true;
            ReportPageHelper.ApplyA4Landscape(reportViewer);
            reportViewer.RefreshReport();
        }
    }
}
