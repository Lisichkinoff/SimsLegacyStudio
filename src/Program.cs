using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Windows.Forms;

[assembly: System.Reflection.AssemblyTitle("Sims Legacy Studio")]
[assembly: System.Reflection.AssemblyDescription("Семейные древа для The Sims 4")]
[assembly: System.Reflection.AssemblyProduct("Sims Legacy Studio")]

namespace SimsLegacy
{
    internal static class Program
    {
        internal const string MutexName = @"Local\SimsLegacyStudio.Library.v1";

        [STAThread]
        private static void Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            if (args.Length > 0 && args[0] == "--install-update")
            {
                UpdateInstaller.Run(args);
                return;
            }

            Guid updateId = Guid.Empty;
            int installerId = 0;
            bool restarting = args.Length == 3 && args[0] == "--finish-update" &&
                Guid.TryParseExact(args[1], "N", out updateId) && int.TryParse(args[2], out installerId) && installerId > 0;
            using (var mutex = new Mutex(false, MutexName))
            {
                bool locked;
                try { locked = mutex.WaitOne(restarting ? 15000 : 0); }
                catch (AbandonedMutexException) { locked = true; }
                if (!locked)
                {
                    AppNotice.Show("Sims Legacy Studio уже открыта.", "Sims Legacy Studio", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
                try
                {
                    if (restarting) UpdateInstaller.Finish(updateId, installerId);
                    string directory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SimsLegacyStudio");
                    Directory.CreateDirectory(directory);
                    string path = Path.Combine(directory, "library.json");
                    LibraryStore.Configure(path);
                    bool loadedFromDisk;
                    var library = Load(path, out loadedFromDisk);
                    if (library.Trees.Count == 0) library.Trees.Add(Dynasty.Example());
                    Application.Run(new MainWindow(library, path, loadedFromDisk));
                }
                catch (Exception ex)
                {
                    AppNotice.Show("Не удалось открыть приложение. " + ex.Message, "Sims Legacy Studio", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
                finally { mutex.ReleaseMutex(); }
            }
        }

        private static Library Load(string path, out bool loadedFromDisk)
        {
            loadedFromDisk = false;
            string original = null;
            if (File.Exists(path))
            {
                try
                {
                    var library = Storage.ReadLibrary(path);
                    loadedFromDisk = true;
                    return library;
                }
                catch (Exception)
                {
                    original = path + ".backup-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + "-" + Guid.NewGuid().ToString("N");
                    File.Copy(path, original);
                }
            }

            var recovered = OfferRecovery(path, original == null ? "Файл библиотеки отсутствует." : "Библиотека не открылась.");
            if (recovered != null)
            {
                loadedFromDisk = true;
                return recovered;
            }
            if (original != null)
                AppNotice.Show("Библиотека не открылась. Исходный файл сохранён по пути\n" + original +
                    "\nДоступные копии можно открыть через «Мои династии → Резервные копии».",
                    "Sims Legacy Studio", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return new Library { Trees = new List<Dynasty>() };
        }

        private static Library OfferRecovery(string path, string problem)
        {
            LibraryBackups.Copy[] copies;
            try { copies = new LibraryBackups(path).List(); }
            catch (IOException) { return null; }
            catch (UnauthorizedAccessException) { return null; }
            foreach (var copy in copies)
            {
                Library recovered;
                try { recovered = LibraryStore.Load(copy.Path, false); }
                catch (Exception) { continue; }
                if (recovered.Trees.Count == 0) continue;
                if (AppNotice.Show(problem + " Восстановить библиотеку из последней доступной копии?\n\n" + copy,
                    "Sims Legacy Studio", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) break;
                try
                {
                    LibraryStore.Save(path, recovered);
                    return recovered;
                }
                catch (Exception ex)
                {
                    AppNotice.Show("Не удалось восстановить библиотеку. " + ex.Message,
                        "Sims Legacy Studio", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    break;
                }
            }
            return null;
        }
    }
}
