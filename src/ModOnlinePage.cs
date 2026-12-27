using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace SimsLegacy
{
    internal sealed partial class MainWindow
    {
        private sealed partial class ModsPage
        {
            private static void OpenLink(Control owner, string url)
            {
                try { ModOnline.Browse(url); }
                catch (Exception ex) { AppNotice.Show(owner, ex.Message, "Открытие ссылки"); }
            }

            private async void Internet()
            {
                using (var dialog = new ModSearchPage(query.Input.Text) { Favorite = Favorite })
                    await dialog.OpenAsync(this);
            }

            private async void Updates()
            {
                var files = catalog.Files.Where(m => !m.Trashed && !String.IsNullOrEmpty(settings.Get(m).Source))
                    .GroupBy(m => settings.Id(m)).Select(g => g.First()).ToList();
                if (files.Count == 0)
                {
                    AppNotice.Show(this, "Выберите мод и откройте «Карточка». Укажите MCCC, MC Woohoo или проект с релизами GitHub и установленную версию.", "Обновления модов");
                    return;
                }
                using (var dialog = new Dialog("Обновления модов", 790, 580, "Проверить", "Закрыть"))
                {
                    dialog.Note("Проверка запросит версии у Deaderpool или GitHub. Файлы останутся на компьютере. После установки обновления исправьте версию в карточке мода.", 50);
                    var list = new AppList { Height = Math.Max(130, Math.Min(230, host.ClientSize.Height - 480)), AccessibleName = "Поддерживаемые моды" };
                    var note = Ui.Label("", 13, Theme.Muted);
                    note.UseMnemonic = false;
                    note.Height = 78;
                    var errors = new Dictionary<string, string>();
                    list.SelectedIndexChanged += (s, e) =>
                    {
                        if (list.SelectedIndex < 0) return;
                        var m = files[list.SelectedIndex];
                        var info = settings.Get(m);
                        note.Text = m.Relative + "\n" + info.Source + "  ·  Установлено " + (String.IsNullOrEmpty(info.Installed) ? "?" : info.Installed)
                            + "  ·  Последняя версия " + (info.Latest ?? "?") + "  " + info.Checked +
                            "\n" + (errors.ContainsKey(info.Source) ? errors[info.Source] : info.Update);
                    };
                    Action refresh = () =>
                    {
                        int current = Math.Max(0, list.SelectedIndex);
                        list.Items.Clear();
                        foreach (var m in files)
                        {
                            var info = settings.Get(m);
                            list.Items.Add((errors.ContainsKey(info.Source) ? "Ошибка проверки" : info.Update) + "   ·   " + m.Name);
                        }
                        list.SelectedIndex = current;
                    };
                    dialog.Add(list);
                    dialog.Add(note);
                    dialog.Add(Ui.Button("Страница релизов", "export", 200, 36, () =>
                    {
                        if (list.SelectedIndex >= 0) OpenLink(dialog, ModOnline.Page(settings.Get(files[list.SelectedIndex]).Source));
                    }));
                    refresh();
                    dialog.CanAcceptAsync = async () =>
                    {
                        errors.Clear();
                        var sources = files.Select(m => settings.Get(m).Source).Distinct().ToList();
                        var versions = await host.RunWithProgress("Поиск обновлений модов", () =>
                        {
                            var results = new Dictionary<string, string>();
                            foreach (string source in sources)
                            {
                                try { results[source] = ModOnline.Latest(source); }
                                catch (Exception ex) { errors[source] = "Не удалось проверить. " + ex.Message; }
                            }
                            return results;
                        }, dialog);
                        foreach (var m in files)
                        {
                            var info = settings.Get(m);
                            if (!versions.ContainsKey(info.Source)) continue;
                            info.Latest = versions[info.Source];
                            info.Checked = DateTime.Now.ToString("dd.MM.yyyy HH:mm");
                            settings.Metadata[settings.Id(m)] = info;
                        }
                        refresh();
                        settings.Log.Summarize(catalog, settings);
                        Fill();
                        try { SaveSettings(); }
                        catch (Exception e) { throw new InvalidDataException(e.Message); }
                        return false;
                    };
                    await dialog.OpenAsync(this);
                }
            }
        }
    }
}
