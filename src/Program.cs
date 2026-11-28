using System;
using System.Drawing;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace LunaPatcher
{
    internal static class Program
    {
        [STAThread]
        private static int Main(string[] args)
        {
            if (args.Length != 0)
            {
                Console.SetOut(new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false)) { AutoFlush = true });
                Console.SetError(new StreamWriter(Console.OpenStandardError(), new UTF8Encoding(false)) { AutoFlush = true });
                if ((args.Length != 3 && args.Length != 4) || args[0] != "--patch" ||
                    (args.Length == 4 && args[3] != "--latency-only"))
                {
                    Console.Error.WriteLine("LunaPatcher.exe --patch <source.apk> <sortie.apk> [--latency-only]");
                    return 2;
                }
                try
                {
                    Patcher.Run(args[1], args[2], args.Length == 3, false, Console.WriteLine);
                    Console.WriteLine(Path.GetFullPath(args[2]));
                    return 0;
                }
                catch (Exception ex) { Console.Error.WriteLine(ex.Message); return 1; }
            }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainWindow());
            return 0;
        }
    }

    internal sealed class MainWindow : Form
    {
        private readonly TextBox source = new TextBox { ReadOnly = true, Dock = DockStyle.Fill };
        private readonly Button browse = new Button { Text = "Parcourir…", AutoSize = true };
        private readonly CheckBox adapt = new CheckBox {
            Text = "Adapter le décodeur à la résolution négociée (TCL)", Checked = true, AutoSize = true
        };
        private readonly Button create = new Button { Text = "Créer l’APK signé…", AutoSize = true, Enabled = false };
        private readonly Label status = new Label { Text = "Choisis l’APK Amazon Luna pour Android TV.", AutoEllipsis = true, Dock = DockStyle.Fill };
        private bool busy;

        internal MainWindow()
        {
            Text = "Luna Patcher";
            Font = new Font("Segoe UI", 10f);
            AutoScaleMode = AutoScaleMode.Font;
            ClientSize = new Size(610, 225);
            MinimumSize = new Size(550, 260);
            StartPosition = FormStartPosition.CenterScreen;
            var grid = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(16), ColumnCount = 2, RowCount = 5 };
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            for (int i = 0; i < 4; i++) grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            grid.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            var heading = new Label { Text = "APK Amazon Luna", AutoSize = true };
            grid.Controls.Add(heading, 0, 0);
            grid.Controls.Add(source, 0, 1);
            grid.Controls.Add(browse, 1, 1);
            grid.Controls.Add(adapt, 0, 2); grid.SetColumnSpan(adapt, 2);
            grid.Controls.Add(create, 0, 3);
            grid.Controls.Add(status, 0, 4); grid.SetColumnSpan(status, 2);
            adapt.Margin = new Padding(3, 12, 3, 10);
            status.Margin = new Padding(3, 10, 3, 0);
            Controls.Add(grid);
            AcceptButton = create;
            browse.Click += SelectInput;
            create.Click += CreateOutput;
            FormClosing += delegate(object sender, FormClosingEventArgs e) { if (busy && e.CloseReason == CloseReason.UserClosing) e.Cancel = true; };
        }

        private void SelectInput(object sender, EventArgs e)
        {
            using (var picker = new OpenFileDialog { Filter = "Application Android (*.apk)|*.apk", Title = "Choisir l’APK Amazon Luna" })
            {
                if (picker.ShowDialog(this) != DialogResult.OK) return;
                source.Text = picker.FileName;
                create.Enabled = true;
                status.Text = "Prêt.";
            }
        }

        private async void CreateOutput(object sender, EventArgs e)
        {
            string input = source.Text, output;
            bool adaptSize = adapt.Checked, replace;
            using (var picker = new SaveFileDialog {
                FileName = String.Equals(Path.GetFileName(input), "LunaPatched.apk", StringComparison.OrdinalIgnoreCase)
                    ? "LunaPatched-TCL.apk" : "LunaPatched.apk",
                InitialDirectory = Path.GetDirectoryName(input), Title = "Enregistrer l’APK corrigé",
                Filter = "Application Android (*.apk)|*.apk", DefaultExt = "apk", OverwritePrompt = true
            })
            {
                if (picker.ShowDialog(this) != DialogResult.OK) return;
                output = picker.FileName;
                replace = File.Exists(output);
            }
            busy = true;
            create.Enabled = browse.Enabled = adapt.Enabled = false;
            IProgress<string> progress = new Progress<string>(s => status.Text = s);
            try
            {
                await Task.Run(() => Patcher.Run(input, output, adaptSize, replace, progress.Report));
                status.Text = "APK signé et vérifié.";
                MessageBox.Show(this, output, "APK signé et vérifié", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                status.Text = "Échec du traitement.";
                MessageBox.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally { busy = false; create.Enabled = browse.Enabled = adapt.Enabled = true; }
        }
    }
}
