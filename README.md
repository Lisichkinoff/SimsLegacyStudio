# Sims Legacy Studio

[Русская версия](README.ru.md)

Sims Legacy Studio is a Windows family tree editor for The Sims 4. Build a legacy across generations, keep a family chronicle, and import Sims and their relationships from your saves. The app stores your library locally. The default interface is Russian. Settings includes an English beta for navigation and common controls. Some dialogs and descriptions remain in Russian.

## Getting started

1. On Windows 10 or 11, download `SimsLegacyStudio.exe` and run it from a folder you can write to. [Download the latest release](https://github.com/Lisichkinoff/SimsLegacyStudio/releases/latest)
2. Explore the demo family, or start an empty tree under **My Legacies** (`Мои династии`) → **New Legacy** (`Новая династия`).
3. Select a Sim and open **Relationships** (`Связи`). Choose a relationship type, then find an existing profile by name or create a new one. You can add sibling relationships directly. Former partners appear with a broken-heart icon on the tree and are listed on both profiles.

Open **Pet Family Tree** (`Древо животных`) to add pets manually, record their relatives, and link them to their owners. Select a small pet portrait next to a Sim to jump to that pet’s profile on its tree.

In **Appearance** (`Оформление`), choose a portrait layout, background color or image, connector color, and whether to show the grid and labels. Switch between light and dark modes under **Settings** (`Настройки`) → **App Theme** (`Тема приложения`).

## Home

Continue the active legacy, open recent events and photos, or check profiles for possible duplicates, missing data and contradictory relationships. The mod summary comes from the last scan and tracked release checks. Choose the game executable on first launch. Settings includes a lavender palette, a compact sidebar and 90–110% scaling for text and selected controls.

## Single-window navigation

Editors, settings, appearance, help and file selection open inside the main window. Press **Назад**, **Esc** or **Alt + Left** to return without saving the current page. Nested pages preserve the previous form. Save changes to settings or appearance before switching sections in the sidebar. Use **Быстрый переход** or paste a folder path and press **Перейти**. Multi-file imports support **Ctrl**, **Shift** and **Ctrl+A**.

## Mods

Open **Моды** to scan the default Sims 4 Mods directory or select another folder with **Папка Mods**. The app scans `.package` and `.ts4script` files recursively, skipping reparse points. Use **Сканировать** after making external changes.

- Search by name, folder, author or category. Click a column heading to sort by name, category or author. Edit inferred metadata in **Карточка**. The preview pane shows supported embedded thumbnails and matching PNG or JPEG files such as `Dress.preview.jpg`.
- Use **Все моды** to filter SHA-256 duplicates, potential conflicts, read errors, disabled files and trash. **Подробности** lists matches. Shared resource keys or Python module paths can be intentional.
- Close the game before changing files. **Отключить** adds `.disabled`. **Включить** reverses it. **В корзину** adds `.sls-trash` in place. Select **Корзина → Восстановить** to restore the previous state. Occupied names are never overwritten. Only files trashed in the app can be recovered here.
- **Помощник 50/50** tests subsets of enabled files. Back up your save first. Reproduce the issue on a test save, exit without saving, then choose **Продолжить тест** to report the outcome or restore the original set. The test persists across restarts and uses `.sls-test` for temporary exclusions. Dependencies and multiple faulty files can mislead the test.
- **Обновления → Проверить** checks MCCC, MC Woohoo and configured GitHub releases on request. The app recognizes the standard filenames for these two mods and Sims 4 Community Library. Set your installed version and optional GitHub source (`owner/repository`) under **Карточка**. Install updates manually.
- **Найти моды** searches Mod The Sims, The Sims Resource and Sims 4 Updates together or individually. Pick a topic or enter a mod name. Common Russian terms are translated to English. The app combines listings and shows descriptions, authors and previews where available. A plus sign after the page count means you can load more. Select **Ещё моды** or the right arrow on the last loaded page to fetch the next results and jump to the first new page. Previously loaded pages retain their order. The app has no fixed page limit. Availability depends on each catalog. Select **Назад** to return to the same results page or **Открыть на сайте** to open the selected listing in your default browser.

Settings, versions and test progress live in `%LOCALAPPDATA%\SimsLegacyStudio\mods.json`, separately from dynasty exports. The local scan does not upload files.

### Mod tools

Use Ctrl or Shift to select multiple files and toggle them together. Use **Инструменты** for named profiles with optional save-slot links, bookmarks saved from search results, category or author folders, scan history, post-patch review and full Mods backups. Profiles are applied manually and disable files outside the selected set. Dependency checks cover known MCCC modules and required filenames entered in the mod card. LastException matches are troubleshooting leads. Confirm patch compatibility with the creator before marking files as reviewed.

Open **CC-галерея** for a paged gallery. On an imported Sim’s profile, use **CC из сохранения** and select a save. The lookup matches the game ID and outfit part IDs to CASP resources in installed packages. Multiple matching files are marked **(?)**. Results can include overrides and disabled packages. They do not establish which file the game loaded.

## Photo Studio

Open a legacy and choose **Фотостудия**. Photos from profiles and the chronicle appear alongside imported pictures. Choose **Семейная книга PDF** here or in **Экспорт** to generate an illustrated A4 family book with biographies by generation, a chronological timeline and an album. Pages are images, so text cannot be selected in the PDF.

- Use **Добавить фото** to import multiple files into a legacy and optionally assign a generation. The app stores JPEG copies up to 1600 pixels on the longest side and leaves original files in place.
- To capture new screenshots, enable **Автоимпорт** and select a folder, a destination legacy and an optional generation. The app checks that folder every five seconds while running, even if you open another legacy. Existing files at setup time and subfolders are skipped. **Найти дубли** lists identical pictures in this legacy and can check a folder for byte-identical files using SHA-256.
- Click a photo, select a character and click their position to place a pin. Use **Отметки** to edit captions, album membership, generation and participants. Filters let you find photos by album, generation and character.
- Check photos in order, then choose **В альбом** to create or expand a named album. Filter by album, select all and choose **Альбом PDF** to export. Tagged or collected profile and chronicle images are stored as independent copies. Backups and .simslegacy exports include studio images. Images are stored separately from local JSON.
- **Коллаж, пост, комикс** previews and saves a PNG collage, square post, portrait post or story with up to nine photos. For comics, select up to six photos and enter a speaker and dialogue for each panel.

## Import from a Sims 4 save

1. Save your game in The Sims 4. In Sims Legacy Studio, select **From Game** (`Из игры`) and open a `Slot_*.save` file from `Documents\Electronic Arts\The Sims 4\saves`.
2. Choose a household and decide whether to include its relatives from other households.
3. Select the Sims you want to import into a new or existing legacy. The app reads names, life stages, recognized traits, and family relationships from the save.

The app reads the save locally. You can add portraits to Sim profiles manually. Ancestors whose names are missing appear as **Unknown Ancestor** (`Неизвестный предок`).

### Automatically add new Sims

Auto-import is off by default. In **Settings** (`Настройки`), enable **Automatically add new Sims** (`Автоматически добавлять новых симов`). Choose the main `Slot_*.save` file, the in-game household, and the destination legacy. You can include relatives from other households. If you use **Save As** to create a new slot, select the new file in Settings.

While the app is open, it checks the selected file after you save the game. Depending on the data available, it adds names, life stages, recognized traits, custom career names, death status, and relationships involving the new Sims. Edits to existing profiles are preserved, and imported profiles stay in the legacy if you turn auto-import off.

### Import from MC Command Center (MCCC)

In Sims Legacy Studio, open **Import** (`Импорт`) → **MCCC Reports and GEDCOM** (`Отчёты MCCC и GEDCOM`). Select one or more files, then choose the Sims to import.

- **Names and traits.** In-game, open **MC Command Center → Sim Commands → Logging Commands → Log Sim Details**. Enable **Traits** and select **Create Detail Log**. Import the `MCCC_SimDetails_*.log` file from the mod folder. [Example of creating a detail log](https://www.patreon.com/egwarhammer/posts/mcccs-sim-detail-23680640)
- **Sims on the current lot.** Enter `get_pop s m lot` in the in-game console and import the resulting `MCCC_GetPop_*.log` file. [MCCC command reference](https://deaderpool-mccc.com/mccomandcenter.html)
- **Family relationships.** Install the **MC Gedcom** module, then enter `gedcom FirstName LastName` in the in-game console, using your Sim’s name. Import the resulting `.ged` file from the mod folder. [MC Gedcom documentation](https://deaderpool-mccc.com/mcgedcom.html)

## Family chronicle

Open **Family Chronicle** (`Хроника семьи`) → **Add Event** (`Добавить событие`) in the legacy you want to record. Give the event a title and select a type. You can also enter a date (`DD.MM.YYYY`), generation number, and description, attach a screenshot, and select the Sims or pets involved. Events appear newest first, with undated entries at the bottom. The chronicle and its screenshots are included in `.simslegacy` exports.

## Save, share, and restore

- **Share a legacy.** Use **Export** (`Экспорт`) to save a `.simslegacy` project or a PNG image of the tree. Open shared project files from **My Legacies** (`Мои династии`).
- **Back up the entire library.** Open **My Legacies** (`Мои династии`) → **Backups** (`Резервные копии`) to create a manual backup, save a separate backup file, or restore from a copy. The app backs up the current library before restoring another copy.
- **Restore a deleted Sim or pet.** Under **Backups** (`Резервные копии`) → **Deleted Profiles** (`Удалённые карточки`), restore an individual profile with its photos and any relationships that still fit the current tree. A relationship between two deleted profiles can return once you restore both.
- **Recover a missing or damaged library.** At startup, the app offers to restore the most recent usable local backup if it cannot find or open the library file.

Close the game before backing up or restoring game files. **Главная → Слоты игры** backs up one or all primary save files and restores a single slot. **Моды → Инструменты → Резервные копии Mods** restores the entire selected folder. Current files are backed up first and the former Mods folder is also retained beside the replacement as `.old-…`. Allow enough disk space. These separate backups live in `%LOCALAPPDATA%\SimsLegacyStudio\game-backups`.

Starting with 1.10, `%LOCALAPPDATA%\SimsLegacyStudio\library.json` indexes individual revisions in `library.json.trees` and photos in `photos`. The original JSON is kept as `library.json.pre-1.10` on migration. Use the self-contained project or backup files for transfers. They require 1.10 or later. Legacy JSON remains readable. Automatic backups are stored in `%LOCALAPPDATA%\SimsLegacyStudio\backups`. The app keeps up to seven daily copies and up to ten copies made before manual imports, legacy deletions, or restores. Manual backups are kept indefinitely.

## Updates

The app checks for updates at startup. To check manually, open **Updates** (`Обновления`) → **Check for Updates** (`Проверить обновления`). Starting with version 1.6.0, the app downloads updates directly from the public GitHub releases. After you confirm, it downloads the EXE, verifies its version and SHA-256 checksum, saves your changes, and restarts. Your library is stored separately from the executable.

If you’re using a version earlier than 1.6.0, download the current EXE once to switch to the current updater. [GitHub Releases](https://github.com/Lisichkinoff/SimsLegacyStudio/releases/latest)

## Build from source

Run `.\build.ps1` from the repository folder in PowerShell. The script uses the .NET Framework compiler included with Windows and embeds the demo portraits and app icon in the executable.

To publish a release, update `VERSION`, push the commit, and push the matching tag, such as `v1.7.0`. GitHub Actions builds the EXE and attaches it to the release. For a tag that’s already on GitHub, you can run **Actions → Publish Windows release** manually.

## Credits and save format references

The demo portraits in `assets/portrait-0.jpg` through `assets/portrait-8.jpg` were generated with ImageGen. The images depict fictional characters.

- [LlamaLogic save file schema](https://github.com/Llama-Logic/LlamaLogic/blob/main/LlamaLogic.Protobuf/Protos/FileSerialization.proto)
- [EA modder notes on family relationships](https://forums.ea.com/blog/the-sims-game-info-hub-en/the-sims-4-code-changes-for-modders---feb-3rd-base-game-update/13120743)
- [MySaveFile genealogy fields](https://github.com/imananana/MySaveFile/blob/main/src/lib/parser/genealogy.ts)
- [MySaveFile trait IDs](https://github.com/imananana/MySaveFile/blob/main/src/data/stockTraits.ts)
