# Справочник разработчика

## Карта кода

Файлы интерфейса лежат в `src/UI/`, интеграция с Windows — в `src/Platform/`. В последнем столбце указаны точки входа для поиска по имени.

| Что меняется | Где начать | Что искать |
| --- | --- | --- |
| Запуск, один экземпляр на профиль, команды `--toggle` и `--exit` | [Program.cs](../src/Program.cs) | `Main`, `Run`. Здесь связываются хранилище, `PlatformServices` и `DesktopUi`. |
| Закрепления, перетаскивание, отрисовка Dock | [DockSurface.cs](../src/UI/DockSurface.cs), [DesktopUi.cs](../src/UI/DesktopUi.cs), [DockItem.cs](../src/DockItem.cs) | `DockPins` восстанавливает приложения, папки и разделители в порядке закрепления. `DockSurface.Render` размещает их на панели. |
| Конструктор значков | [IconEditor.cs](../src/UI/IconEditor.cs), [DesktopIcons.cs](../src/UI/DesktopIcons.cs), [IconDesign.cs](../src/IconDesign.cs) | `IconFor` связывает значок с приложением или папкой. `IconDesign.Render` рисует один и тот же вариант для редактора, Пуска и Dock. Импортированное изображение хранится в профиле. |
| Верхняя строка и область уведомлений | [StatusBarWindow.cs](../src/UI/StatusBarWindow.cs), [StatusBarPosition.cs](../src/Platform/StatusBarPosition.cs), [NotificationArea.cs](../src/Platform/NotificationArea.cs) | `DesktopUi.SyncScreens` создаёт строку на выбранных мониторах. В обычном режиме она резервирует место через Windows AppBar. При замене панели [TrayHost.cs](../src/Platform/TrayHost.cs) получает регистрации приложений и передаёт их Explorer. В совмещённом и пробном режимах он работает, пока раскрыта полоса значков. `NotificationArea` копирует HICON из регистрации и доставляет приложению щелчки. |
| Оформление меню верхней строки | [StatusMenuStyles.xaml](../src/UI/StatusMenuStyles.xaml), [StatusMenuChrome.cs](../src/UI/StatusMenuChrome.cs), [StatusMenus.cs](../src/UI/StatusMenus.cs) | Встроенный словарь XAML задаёт шаблоны бегунка, переключателей и строк выбора. Окно применяет цвета темы и анимацию появления через `Show`. |
| Меню звука | [StatusMenus.Sound.cs](../src/UI/StatusMenus.Sound.cs), [AudioEndpoints.cs](../src/Platform/AudioEndpoints.cs) | Core Audio перечисляет устройства воспроизведения и записи. Уровень и mute относятся к показанному устройству. Выбор меняет устройства по умолчанию для консоли и мультимедиа. |
| Меню сети и раскладки | [StatusMenus.cs](../src/UI/StatusMenus.cs), [SystemRadios.cs](../src/Platform/SystemRadios.cs), [WirelessNetworks.cs](../src/Platform/WirelessNetworks.cs), [KeyboardTarget.cs](../src/Platform/KeyboardTarget.cs) | Windows.Devices.Radios управляет Bluetooth и Wi-Fi, системный диспетчер радиосвязи — авиарежимом. Native Wi-Fi обслуживает подключения. Меню раскладки переключает поток ввода активного приложения. |
| Появление значков и перенос из Проводника | [DockItemMotion.cs](../src/UI/DockItemMotion.cs), [ShortcutPins.cs](../src/Platform/ShortcutPins.cs) | `DockItemMotion` анимирует изменения списка. `ResolveDrop` обрабатывает EXE, папки и ярлыки, включая приложения Microsoft Store. `DropFiles` сохраняет закрепления в порядке вставки. |
| Автоскрытие и несколько мониторов | [DesktopUi.cs](../src/UI/DesktopUi.cs), [WindowList.cs](../src/Platform/WindowList.cs), [ScreenInfo.cs](../src/Platform/ScreenInfo.cs) | `CoveredScreens` определяет перекрытые экраны, `UpdateVisibility` решает, когда показать Dock, `SetRevealed` анимирует его. |
| Пуск, поиск, страницы, клавиатура | [LaunchSurface.cs](../src/UI/LaunchSurface.cs), [LaunchGrid.cs](../src/UI/LaunchGrid.cs), [LaunchSearch.cs](../src/LaunchSearch.cs) | `RefreshCatalog` собирает приложения и папки. `LaunchSearch.Find` ранжирует результаты и при отсутствии совпадений пробует вторую раскладку RU/EN. Страницы и клавиатура — `RenderPage` и `OnKey`. Переходы — в `LaunchNavigationMotion.cs`, фон — в `LaunchGlass.cs`. |
| Каталог Windows и папки | [ShellCatalog.cs](../src/Platform/ShellCatalog.cs), [StartFolders.cs](../src/Platform/StartFolders.cs), [LaunchLibrary.cs](../src/LaunchLibrary.cs) | Первые два файла читают приложения, значки и ярлыки Windows. `LaunchLibrary` хранит пользовательский порядок и размещение поверх каталога. Команды интерфейса — в `LaunchFolders.cs` и `LaunchFolderEditor.cs`. |
| Настройки, темы, шрифты и значки | [Preferences.xaml](../src/UI/Preferences.xaml), [Preferences.cs](../src/UI/Preferences.cs), [Appearance.cs](../src/UI/Appearance.cs) | `PreferencesColors.cs` — редактор палитры, `ThemeTransition.cs` — смена темы, `UiFonts.cs` — выбор установленного шрифта, `Visuals.Icon` — оформление значков. |
| Язык установщика и интерфейса | [Lunaris.iss](../packaging/Lunaris.iss), [Localization.cs](../src/Localization.cs), [каталоги переводов](../src/Languages/) | Установщик записывает `InstallLanguage` в `HKCU\Software\LunarisDock`. Значение `Language` в профиле имеет приоритет. Новые строки добавляйте с одинаковым ключом и параметрами формата во все пять каталогов. |
| Liquid Glass | [LiquidGlassMaterial.cs](../src/UI/LiquidGlassMaterial.cs), [LaunchGlass.cs](../src/UI/LaunchGlass.cs) | `LiquidGlass` хранится отдельно от цветовой темы. Кисти используются в Dock, Пуске и настройках, а Пуск также преломляет размытый образец фона у кромки окна. |
| Проверка и установка обновлений | [ReleaseUpdates.cs](../src/ReleaseUpdates.cs), [UpdateInstaller.cs](../src/UpdateInstaller.cs), [DesktopUi.cs](../src/UI/DesktopUi.cs), [Preferences.cs](../src/UI/Preferences.cs) | `AutoCheckUpdates` разрешает проверку при запуске и каждые шесть часов. При выключении отменяется только фоновый запрос. Ручная проверка доступна всегда. `ShowUpdateBadge` управляет меткой на «Пуске». Только «Обновить» начинает загрузку. После проверки пакета `--apply-update` ждёт штатного выхода Dock, запускает Inno Setup либо заменяет файлы portable и перезапускает Dock. |
| Клавиша Win, штатный Пуск, замена панели задач | [PlatformServices.cs](../src/Platform/PlatformServices.cs) | `WinKey.cs`, `WindowsStartRedirect.cs`, `TaskbarGuard.cs`. Последний также восстанавливает состояние панели после сбоя. |

## Профили и настройки

В [Models.cs](../src/Models.cs) лежат `UserSettings` и `SettingsStore`. При добавлении поля проверьте начальное значение для нового профиля и чтение старого JSON в `Reading` и `Normalize`. Переключатели, влияющие на вид рабочего стола, вызывают `DesktopUi.Changed()`. Ползунок размера использует `ResizeDock()`, чтобы обновлять Dock во время движения и записывать настройку с задержкой.

`SettingsStore.Load` может менять файлы профиля при восстановлении. Если основной файл отсутствует или повреждён, в него копируются исходные байты рабочей `settings.json.bak`. Повреждённые файлы получают отдельные имена `settings.corrupt-*.json`. Ошибка доступа не считается повреждением. Для проверки используйте отдельный профиль. Флаг `LibraryOrder.Alphabetical` временно отключает ручную сортировку папки, сохраняя порядок в `Items`. В старых профилях запись с `Items` означает ручную сортировку.

| Запуск | Расположение профиля |
| --- | --- |
| Установленная версия | `%LOCALAPPDATA%\LunarisDock\Profile`, в пробном режиме — соседний каталог `Preview` |
| Портативная версия | `Data\Profile` или `Data\Preview` рядом с EXE |
| Задана переменная `LUNARIS_PROFILE` | Указанный абсолютный каталог имеет приоритет в обоих режимах |

Для ручной проверки после `-AppOnly` откройте отдельный PowerShell в корне проекта. Пробный режим оставляет клавишу Win и панель задач под управлением Windows.

```powershell
$env:LUNARIS_PROFILE = Join-Path $PWD 'build\demo-profile'
.\build\LunarisDock.exe --preview
```

Для проверки индикатора на ПК без аккумулятора перед запуском задайте, например, `$env:LUNARIS_PREVIEW_BATTERY = '15'`. Только в `--preview` целое число от 0 до 100 подменяет показания Windows для этой копии. Удалите переменную, чтобы вернуться к системным показаниям.

## Проверки

| Изменение | Команда из корня |
| --- | --- |
| Модели, каталог, отрисовка, анимации | После `-AppOnly` выполните `.\tests\Core.Tests.ps1 -ExePath .\build\LunarisDock.exe`. |
| Окно настроек | `.\tests\Preview.Tests.ps1 -ExePath .\build\LunarisDock.exe -SettingsOnly` |
| Редактор значков, верхняя строка и действия трея | `.\tests\Preview.Tests.ps1 -ExePath .\build\LunarisDock.exe -AppearanceOnly` запускает пробную копию с отдельным профилем и тестовым значком в трее. |
| Устройства и увеличение значков Dock | `.\tests\Preview.Tests.ps1 -ExePath .\build\LunarisDock.exe -DevicesOnly` сверяет меню с состоянием Windows и проверяет края увеличенных значков на экранах. Ключ `-ExerciseAudio` переключает устройства и проверяет восстановление уровней, mute и системных ролей. Ключ `-ExerciseRadios` проверяет переключение Bluetooth и авиарежима на стенде с Ethernet и свободным Bluetooth-адаптером. |
| Верхняя строка при полной замене панели Windows | Включите «Заменять панель задач», затем выполните `.\tests\LiveStatusBar.Tests.ps1 -DockProcessId <PID основного процесса> -ReferenceExe <путь к его EXE>`. Для двух масштабов выберите все экраны в профиле Dock и добавьте `-RequireMixedDpi`. Проверка наблюдает за событиями показа окон Explorer, сверяет рисунок тестового приложения до и после смены значка, проверяет щелчки, выбор команды, меню строки, центр уведомлений, обе точки входа в Пуск. Сетевой сценарий сохраняет подключение. Отдельный сценарий можно выбрать через `-Scenario`. |
| Разворачивание окон при замене панели | `LiveStatusBar.Tests.ps1 -DockProcessId <PID> -ReferenceExe <EXE> -Scenario WorkArea` сверяет рамку развёрнутого окна на каждом экране и нижнюю границу окон, закреплённых через Win+←, Win+→ и перетаскивание к обоим краям. После отцепления за заголовок сверяется исходный размер. Для этого сценария освободите нижний край от сторонних панелей. Его можно запускать и с выключенной верхней строкой Lunaris. |
| Восстановление отступа верхней строки | `.\tests\LiveStatusBar.Tests.ps1 -DockProcessId <PID> -ReferenceExe <EXE> -Scenario AppBarRecovery` при включённой замене панели на короткое время снимает резерв видимой строки Lunaris и проверяет, что Dock сам вернул отступ на каждом выбранном экране. Проводник продолжает работать. Сценарий запускается отдельно от `All`. |
| Полноэкранный режим и персонализация строки | В Preview используйте `-ShellLayoutOnly` для перетаскивания, скрытия и восстановления значков, обычного и безрамочного окна. `-FullscreenOnly` трижды переключает настоящий DXGI swap chain в полноэкранный режим и проверяет возврат Пуска. Для установленной копии с заменой панели у LiveStatusBar доступен `-Scenario Fullscreen`. |
| Поиск, папки и сортировка Пуска | Та же команда Preview с `-LibraryOnly`. Проверки Пуска и настроек управляют мышью и окнами текущего рабочего стола. |
| Состав portable ZIP и пути профилей | `.\build.ps1 -PortableOnly`, затем `.\tests\Portable.Tests.ps1 -PackageOnly`. |
| Повторная упаковка и сохранность данных | `.\tests\Portable.Publish.Tests.ps1` проверяет публикацию и откат во временном каталоге. |

Полный прогон из ZIP, проверка на двух экранах и расположение журналов описаны в [приёмке portable](../tests/Проверка%20переносимой%20сборки.md). Проверки установки, удаления, перезапуска Explorer и блокировки экрана выполняются в тестовой учётной записи или ВМ по [инструкции для оболочки](../tests/Проверка%20оболочки.md).

## Обновление из приложения

Для тега `v<версия>` приложите к выпуску файлы `LunarisDock-<версия>-x64-Setup.exe`, `LunarisDock-<версия>-x64-Portable.zip` и одноимённые `.sha256` из сборки. Версия в теге, пакете и EXE должна совпадать. До появления пары из пакета и контрольной суммы кнопка установки недоступна, ссылка на выпуск остаётся. Загрузка ограничена 32 МиБ на пакет. Проверяются SHA-256 из файла с именем пакета и, если указан, digest GitHub. При изменении состава ZIP синхронизируйте `PortableFiles` со списком в `Publish-Portable.ps1`.

Проверяйте переход между двумя версиями на отдельной копии. В portable запустите старую версию с `--preview`, нажмите «Обновить» и проверьте новую версию, сохранность `Data` и повторный запуск с `--preview`. Для установки через Inno Setup используйте тестовую учётную запись в обычном режиме. Проверьте, что при запуске с `/LUNARISUPDATE=1` автозапуск, выбранный язык и удалённые ярлыки остаются без изменений. Сборка из `build` без регистрации установки не запускает инсталлятор.

## Публикация

1. Версия приложения указана в [AssemblyInfo.cs](../src/AssemblyInfo.cs), версия пакета — в [build.ps1](../build.ps1). При смене версии найдите прежний номер через `git grep -n -F` с номером как аргументом. Он также используется в настройках сборки установщика, путях тестов и ссылках README.
2. Для выпуска выполните `.\build.ps1` из чистой копии коммита. Установщик описан в [Lunaris.iss](../packaging/Lunaris.iss), ZIP формирует [Publish-Portable.ps1](../scripts/Publish-Portable.ps1) по списку файлов. Скрипты кладут результат в `release/<версия>/`. В GitHub Releases к тегу этого коммита прикладываются `*-Setup.exe`, `*-Portable.zip` и оба файла `.sha256`. В README и описании релиза первой идёт ссылка на установщик.
3. В Git добавляйте нужные файлы по именам. [.gitignore](../.gitignore) разрешает конкретные пути. Если новый документ скрыт, проверьте его через `git check-ignore -v` и добавьте исключение для этого файла. Перед отправкой проверьте `git diff --cached`, список файлов и данные автора и коммитера (`git var GIT_AUTHOR_IDENT`, `git var GIT_COMMITTER_IDENT`). Для публичного коммита можно использовать адрес GitHub noreply или подпись проекта из истории. Каталоги `build/`, `release/`, профили и журналы остаются локально.
4. Для галереи README используйте демонстрационный профиль **и** нейтральный фон. Обычный `qa/Capture.ps1` может снять текущие обои и названия установленных приложений даже на отдельном рабочем столе. Перед публикацией просмотрите кадры и проверьте метаданные PNG. Публичные изображения лежат в [docs/screenshots](screenshots/).
