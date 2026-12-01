using System;
using System.Windows.Forms;
using LavinTools;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        // Compatibility check:  LavinDecrypter.exe --selftest <path-to>\tests\vectors
        if (args.Length >= 2 && args[0] == "--selftest")
        {
            MessageBox.Show(SelfTest.Run(args[1]), "Lavin self-test");
            return;
        }
        Application.Run(new BatchToolForm(ToolMode.Decrypt));
    }
}
