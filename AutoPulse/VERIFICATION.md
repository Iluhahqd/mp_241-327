# Как проверить АвтоПульс

Команды из корня репозитория для .NET 10 SDK

```sh
dotnet build AutoPulse/AutoPulse.slnx -c Release
dotnet test AutoPulse/AutoPulse.slnx -c Release --no-build --no-restore
dotnet run --project AutoPulse/src/AutoPulse.Desktop -c Release --no-build
```

На Windows, если в PATH есть только системная среда выполнения, вместо `dotnet` можно использовать `powershell.exe -NoProfile -File .vscode/dotnet-win.ps1`. Для обычного запуска есть [Run.cmd](Run.cmd).

## Проверка на macOS

Запуск из ZIP и все 40 тестов прошли в трёх конфигурациях.

| Система | Процессор | Размер окна при проверке |
| --- | --- | --- |
| [macOS 15](https://github.com/Iluhahqd/mp_241-327/actions/runs/51683895760/job/159765677874) | Apple Silicon | 1024 × 681 |
| [macOS 15](https://github.com/Iluhahqd/mp_241-327/actions/runs/51683895760/job/159765677608) | Intel | 1240 × 888 |
| [macOS 26](https://github.com/Iluhahqd/mp_241-327/actions/runs/51685324522/job/159770366699) | Apple Silicon | 1024 × 674 |

[GitHub Actions](../.github/workflows/autopulse-macos.yml) повторяет тесты на macOS 26 для Apple Silicon и macOS 15 для Intel при изменении кода приложения. Затем скрипт [package.sh](tools/macos/package.sh) собирает автономное приложение. Среда .NET и управляемые сборки входят в исполняемый файл. Библиотеки Avalonia, Skia и HarfBuzz подписываются перед подписью пакета.

Для проверки запуска используется именно ZIP. На каждом Mac сборка распаковывается в новый путь с пробелом, проходит проверку `codesign --verify --deep --strict` и открывается командой `open`. [Проверка окна](tools/macos/check-window.swift) сверяет путь запущенного приложения и идентификатор процесса с информацией об окнах macOS. Архив становится доступен для скачивания, если в течение 40 секунд появилось окно не меньше 900 × 560.

Проверка не включает запуск после скачивания через браузер с пометкой карантина. У пакета локальная подпись, без сертификата Developer ID и нотариального заверения Apple.

## Результаты на Windows x64

Проверено с SDK 10.0.405 и Avalonia 11.3.23. В Release сборка прошла без ошибок и предупреждений. Прошли 40 тестов. Графическое окно запускалось и отвечало на сообщения Windows. Скрипт Run.cmd открывал приложение и завершался после закрытия окна.

| Что проверено | Наблюдение |
| --- | --- |
| Совместимость | Журнал версии 1 с записью ТО и ссылкой регламента прочитан, дополнен, сохранён и прочитан снова. Связь, суммы, осмотр и покупки сохранились. |
| Командная строка | Команды demo, report и forecast выполнены отдельными запусками для файла с датой 11.12.2026. Получено 6 920 ₽ за 30 дней и 10 500 ₽ резерва при редких поездках. |
| Три GLB | Во внешних и внутренних ракурсах, в том числе с открытыми капотом и багажником, доступны все 57 деталей Toyota, 58 деталей Honda и 59 деталей Tesla. Проверены петли, движение стёкол, ручек, зеркал и обшивок вместе с дверями. |
| Контур | Сравнение кадров до и после наведения на передний бампер всех трёх машин. Все изменившиеся пиксели принадлежат бамперу. Проверены отдельные попадания на решётку, эмблему, капот, фары и противотуманки. |
| Переключение | При смене машины обновляются салон и каталог, открытые панели закрываются. Проверены два сменных комплекта дисков для каждой модели и сохранение выбора в JSON. |
| Интерфейс | Снимки Avalonia Headless со Skia при 930×600, 1240×860 и 1440×960. Проверены две темы, фильтры, справка, переключение F11 и Esc, просмотр детали, опрос и формы. |
| Деньги | Ввод через формы дал смету 1 250,50 ₽ и одну фактическую запись на 1 180 ₽. Отдельный тест проверил повторное завершение, исправление и удаление записи. Осмотр не добавил расходов. |
| Документы | Сформированы смета из 11 работ на двух страницах A4 и отчёт с замером и тестовым JPEG. Страницы просмотрены через Poppler. |
| Локальные данные | Тест с EventListener не зафиксировал запросов System.Net.Http при запуске гаража, переключении режимов и прохождении опроса. Тесты после сборки запускались без восстановления NuGet. |

### Скорость отрисовки

На этой машине для буфера 940×430 в Release среднее время одного кадра на серии из 45 ракурсов составило 36,54 мс для Tesla Model 3, 25,94 мс для Honda e и 29,47 мс для Toyota Land Cruiser 200. Замер охватывает метод StudioRenderer.Draw в режиме движения. Вывод окна, обработка ввода, загрузка модели и сглаживание после остановки не входят в замер.

Для повторения замеров и сохранения кадров, тестовых PDF и примеров интерфейса задайте переменную окружения AUTOPULSE_SCREENSHOTS с путём к отдельной существующей папке перед запуском тестов. Пример для PowerShell

```powershell
$env:AUTOPULSE_SCREENSHOTS = (New-Item -ItemType Directory -Force "$env:TEMP/AutoPulse-preview").FullName
dotnet test AutoPulse/AutoPulse.slnx -c Release --no-build --no-restore
```

## Границы проверки

- На macOS 14 и Linux запуск не проверялся. Мобильные сборки исходным решением не предусмотрены.
- Задача сборки VS Code проверена запуском той же команды. Сеанс отладки F5 в редакторе не проводился. Для него требуется расширение Microsoft C#.
- Сетевой адаптер оставался включён. Ссылки поиска проверены по доменам и кодированию параметров. Реальные объявления и доступность внешних площадок не проверялись.
- Родные системные диалоги выбора файла, импорт с физической камеры и повторное открытие файла вручную после перезапуска Desktop не проверялись. Чтение, сохранение, вложения и новый запуск CLI проверялись отдельно.
- Снимки интерфейса не покрывают каждую комбинацию масштаба дисплея, окна и длины пользовательского ввода. Опрос не проходил дорожных испытаний и не является диагностикой.

## Файлы

[Все изменения от исходного коммита](https://github.com/Iluhahqd/mp_241-327/compare/c476e59...autopulse-studio) можно также получить из корня командой `git diff --name-status c476e59 HEAD`.

| Каталог | Файлы |
| --- | --- |
| Корень и .vscode | README.md, tasks.json, launch.json, extensions.json, dotnet-win.ps1 |
| AutoPulse | README.md, Run.cmd, Run.command, MODELS.md, VERIFICATION.md, tools/cars.py, tools/geom.py, tools/simplify.mjs |
| AutoPulse/tools/macos | Info.plist, package.sh, check-window.swift |
| examples | garage.png, light.png, dashboard.png, expenses.png, bumper.png, toyota-open.png, tesla.png, honda.png, три вида салона |
| src/AutoPulse.Core | AutoPulse.Core.csproj, Journal.cs, JournalFile.cs, Garage.cs, DemoJournal.cs, Parts.cs, Urgency.cs, urgency.json |
| src/AutoPulse.Desktop | App.axaml, MainWindow.axaml, MainWindow.axaml.cs, MainWindow.Files.cs, MainWindow.Views.cs, MainWindow.Expenses.cs, MainWindow.Garage.cs, MainWindow.Inspections.cs, MainWindow.Workshop.cs, JournalDialogs.cs, WorkshopDialogs.cs, ReportPdf.cs, SpendingChart.cs |
| src/AutoPulse.Desktop/Studio | CarModel.cs, CarView.cs, StudioRenderer.cs, RimBuilder.cs |
| src/AutoPulse.Desktop/Assets/Cars | Sedan.glb, Hatchback.glb, Crossover.glb |
| tests/AutoPulse.Tests | DesktopTests.cs, StorageTests.cs, GarageTests.cs, ModelTests.cs, UrgencyTests.cs, WorkshopTests.cs |
