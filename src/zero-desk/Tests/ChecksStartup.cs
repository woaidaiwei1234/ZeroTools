using System;
using System.Linq;
using System.Windows.Controls;

namespace Zero
{
    internal static partial class Tests
    {
        static void RunStartup(Desk desk)
        {
            var page = desk.Pages.OfType<StartupPage>().Single();
            desk.ShowPage(desk.Pages.IndexOf(page));

            // 1. Windows StartupApproved binary flag roundtrip
            byte[] onBytes = StartupCatalog.EncodeApproved(true);
            byte[] offBytes = StartupCatalog.EncodeApproved(false);
            Check(onBytes.Length == 12 && StartupCatalog.DecodeApproved(onBytes), "encode/decode enabled StartupApproved");
            Check(offBytes.Length == 12 && !StartupCatalog.DecodeApproved(offBytes), "encode/decode disabled StartupApproved");
            Check(StartupCatalog.DecodeApproved(null), "missing StartupApproved defaults to enabled");

            // 2. UI examples, state filtering, and screenshot
            page.ShowExamples();
            Dispatch();
            Check(page.Get<DataGrid>("Table").Items.Count == 4 && !page.Get<Button>("Toggle").IsEnabled, "startup examples safe by default");
            Click(page.Get<Button>("ShowOff"));
            Check(page.Get<DataGrid>("Table").Items.Count == 1, "filter disabled startup entries");
            Click(page.Get<Button>("ShowOn"));
            Check(page.Get<DataGrid>("Table").Items.Count == 3, "filter enabled startup entries");
            Click(page.Get<Button>("ShowAll"));
            Snap(desk, "startup");
        }
    }
}
