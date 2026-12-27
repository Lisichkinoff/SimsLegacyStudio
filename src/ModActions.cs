using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace SimsLegacy
{
    internal sealed partial class MainWindow
    {
        private sealed partial class ModsPage
        {
            private void SaveSettings() { Storage.Write(store, Storage.Json(settings)); }

            private async void Choose()
            {
                using (var picker = new FilePicker { Title = "Папка модов The Sims 4", FoldersOnly = true, InitialDirectory = settings.Root })
                {
                    if (await picker.OpenAsync(this) != DialogResult.OK) return;
                    string previous = settings.Root;
                    if (settings.Trial != null && !String.Equals(previous, picker.FileName, StringComparison.OrdinalIgnoreCase))
                    {
                        AppNotice.Show(this, "Вернитесь к папке проверки и завершите тест.\n" + previous, "Помощник 50/50");
                        return;
                    }
                    settings.Root = picker.FileName;
                    try { SaveSettings(); }
                    catch (Exception ex) { settings.Root = previous; AppNotice.Show(this, ex.Message); return; }
                    filter.SelectedIndex = 0;
                    query.Input.Clear();
                    await Scan();
                }
            }

            internal async Task Scan(string focus = null, bool reuse = false)
            {
                string error;
                try
                {
                    using (var dialog = new Dialog("Проверка модов", 580, 248, "", null) { Busy = true })
                    using (var cancel = new System.Threading.CancellationTokenSource())
                    {
                        var status = Ui.Label("Поиск файлов в папке Mods…", 14, Theme.Muted);
                        status.Height = 30;
                        var progress = new ProgressBar { Height = 14, Style = ProgressBarStyle.Marquee };
                        dialog.Add(status);
                        dialog.Add(progress);
                        dialog.Add(Ui.Button("Остановить сканирование", null, 220, 36, () => cancel.Cancel()));
                        var shown = dialog.OpenAsync(this);
                        IProgress<Tuple<int, int>> notify = new Progress<Tuple<int, int>>(p =>
                        {
                            if (dialog.IsDisposed) return;
                            status.Text = "Проверка файла " + p.Item1 + " из " + p.Item2;
                            progress.Style = ProgressBarStyle.Continuous;
                            progress.Maximum = p.Item2;
                            progress.Value = p.Item1;
                        });
                        try
                        {
                            catalog = await Task.Run(() => ModCatalog.Scan(settings.Root, settings, reuse ? catalog : null,
                                cancel.Token, (n, total) => notify.Report(Tuple.Create(n, total))));
                        }
                        finally { dialog.Finish(DialogResult.OK); }
                        await shown;
                    }
                    settings.Log.Observe(catalog, settings);
                    Fill(focus);
                    try { SaveSettings(); }
                    catch (Exception ex) { summary.Text = "История не сохранена. " + ex.Message; }
                    return;
                }
                catch (OperationCanceledException)
                {
                    catalog = null;
                    Fill();
                    summary.Text = "Проверка остановлена. Нажмите «Сканировать», чтобы загрузить список.";
                    return;
                }
                catch (Exception ex)
                {
                    catalog = null;
                    Fill();
                    error = ex.Message;
                }
                await AppNotice.Present(this, error, "Проверка модов", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }

            private async void EditMod()
            {
                var m = Selected;
                if (m == null) return;
                var info = settings.Get(m);
                using (var dialog = new Dialog("Карточка мода", 628, 630))
                {
                    dialog.Note(m.Relative + "\nКатегория и автор определены приблизительно. Их можно исправить вручную.", 58);
                    var author = dialog.Field("Автор", m.Author);
                    var category = dialog.Field("Категория", m.Category);
                    var requires = dialog.Field("Обязательные файлы с расширением через точку с запятой", info.Requires);
                    var source = dialog.Field("Источник обновлений", info.Source);
                    dialog.Note("Введите MCCC, MC Woohoo или владельца и репозиторий GitHub в формате автор/проект. Оставьте поле пустым, чтобы отключить отслеживание.", 52);
                    var installed = dialog.Field("Установленная версия, например 1.2.0", info.Installed);
                    dialog.ValidateAndSave = () =>
                    {
                        string id = source.Text.Trim();
                        if (id.Length > 0 && !ModOnline.ValidSource(id)) throw new InvalidDataException("Проверьте формат источника обновлений.");
                        string key = settings.Id(m);
                        var changed = new ModInfo { Author = author.Text.Trim(), Category = category.Text.Trim(),
                            Requires = requires.Text.Trim(), Installed = installed.Text.Trim(), Source = id, Checked = id == info.Source ? info.Checked : null,
                            Latest = id == info.Source ? info.Latest : null };
                        ModInfo previous;
                        settings.Metadata.TryGetValue(key, out previous);
                        settings.Metadata[key] = changed;
                        try { SaveSettings(); }
                        catch (Exception e)
                        {
                            if (previous == null) settings.Metadata.Remove(key);
                            else settings.Metadata[key] = previous;
                            throw new InvalidDataException(e.Message);
                        }
                    };
                    if (await dialog.OpenAsync(this) == DialogResult.OK) await Scan(m.Relative, true);
                }
            }

            internal static void CheckGame()
            {
                foreach (var name in new[] { "TS4_x64", "TS4_DX9_x64", "TS4", "TS4_Launcher_x64" })
                {
                    var games = Process.GetProcessesByName(name);
                    foreach (var process in games) process.Dispose();
                    if (games.Length > 0) throw new InvalidDataException("Закройте The Sims 4 перед изменением файлов.");
                }
            }

            private async void ChangeFile(ModAction action)
            {
                var m = Selected;
                if (m == null || InTrial) return;
                if (action == ModAction.Trash && !m.Trashed &&
                    await AppNotice.Present(this, "Переместить файл в корзину приложения?\n" + m.Relative +
                    "\n\nЕго можно будет вернуть через фильтр «Корзина».", "Корзина", MessageBoxButtons.YesNo,
                    MessageBoxIcon.Question) != DialogResult.Yes) return;
                string error = null;
                try
                {
                    CheckGame();
                    ModMoves.Apply(catalog, new[] { m }, action);
                }
                catch (Exception ex) { error = ex.Message; }
                if (error != null) await AppNotice.Present(this, error, "Изменение мода", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                await Scan(m.Relative, true);
            }

            private async void Diagnose()
            {
                var trial = settings.Trial;
                bool running = InTrial;
                bool valid = false;
                string description;
                if (!running)
                {
                    description = "Помощник будет включать половину подозреваемых файлов за один шаг. Закройте игру и сделайте резервную копию сохранения. Для проверки используйте отдельное сохранение и не сохраняйте игру без модов.\n\n" +
                        "Метод рассчитан на один проблемный файл. Зависимости и конфликты нескольких модов могут исказить результат. Отключённые вручную моды останутся выключенными.";
                }
                else
                {
                    try { valid = trial != null && trial.Candidates.Count > 1 && !trial.Changes(catalog).Any(); }
                    catch (InvalidDataException) { valid = false; }
                    description = valid ? "Шаг " + trial.Round + "  ·  Осталось файлов " + trial.Candidates.Count + "  ·  Включено " + trial.Candidates.Count / 2 +
                        "\n\nЗапустите The Sims 4 и попробуйте повторить ошибку на тестовом сохранении. Выйдите из игры без сохранения. Затем укажите результат." :
                        "Найдены файлы прерванной проверки. Завершите тест, чтобы вернуть их.";
                }
                bool failed = true, stop = false;
                using (var dialog = new Dialog("Помощник 50/50", 650, 520, running ? "Применить" : "Начать", "Отмена"))
                {
                    dialog.Note(description, running ? 106 : 168);
                    if (valid)
                    {
                        var result = dialog.Choice("Что произошло в игре?", new[] { "Ошибка повторилась", "Ошибки нет", "Завершить и вернуть все файлы" }, -1);
                        result.Text = "Выберите результат";
                        dialog.ValidateAndSave = () =>
                        {
                            if (result.SelectedIndex < 0) throw new InvalidDataException("Сначала выберите результат проверки.");
                            failed = result.SelectedIndex == 0;
                            stop = result.SelectedIndex == 2;
                        };
                        var list = new AppList { Height = 108, AccessibleName = "Включённые файлы" };
                        list.Items.AddRange(trial.Candidates.Take(trial.Candidates.Count / 2).ToArray());
                        dialog.Add(list);
                    }
                    else if (running) { stop = true; dialog.SaveButton.Text = "Вернуть всё"; }
                    if (await dialog.OpenAsync(this) != DialogResult.OK) return;
                }

                string suspect = null, error = null;
                try
                {
                    CheckGame();
                    var step = stop ? null : running ? trial.Next(failed) : ModTrial.Start(catalog);
                    if (step != null && step.Candidates.Count == 1) { suspect = step.Candidates[0]; step = null; }
                    var changes = (step == null ? catalog.Files.Where(m => m.Testing) : step.Changes(catalog)).ToList();
                    await host.RunWithProgress("Изменение набора модов", () =>
                    {
                        ModMoves.Apply(catalog, changes, ModAction.Trial);
                        return true;
                    }, this);
                    settings.Trial = step;
                    SaveSettings();
                }
                catch (Exception ex) { error = ex.Message; }
                query.Input.Clear();
                filter.SelectedIndex = 0;
                await Scan(suspect, true);
                if (error != null) AppNotice.Show(this, error, "Помощник 50/50");
                else if (suspect != null) AppNotice.Show(this, "Возможная причина\n" + suspect +
                    "\n\nИсходный набор восстановлен. Отключите подозреваемый файл отдельно и повторите проверку.", "Результат проверки");
                else if (!stop && settings.Trial != null) AppNotice.Show(this, "Включено файлов " + settings.Trial.Candidates.Count / 2 +
                    ". Проверьте ошибку в игре, выйдите без сохранения и нажмите «Продолжить тест». Там же можно вернуть все файлы.", "Набор готов");
            }
        }
    }
}
