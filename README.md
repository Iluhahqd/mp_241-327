# Невретдинов Илья 241-327
# Два учебных приложения на C# и .NET 10

| Проект | Что попробовать | Где открыть |
| --- | --- | --- |
| [Спектр](SPEKTR.md) | Собрать градиент, проверить контраст текста и сохранить фон телефона | [Spektr.slnx](Spektr.slnx) |
| [Автопульс](AutoPulse/README.md) | Посчитать стоимость километра и сравнить бюджет ТО при разном пробеге | [AutoPulse.slnx](AutoPulse/AutoPulse.slnx) |

Обе программы работают на компьютере, интерфейсы написаны на Avalonia. Справка и горячие клавиши доступны по **F1**. Кнопка **Сохранить** записывает текущее состояние в JSON. Через **Открыть** можно продолжить работу с этим файлом.

## Быстрый запуск

Установите [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0). При первом запуске .NET скачает библиотеки из NuGet.

- **VS Code.** Откройте корневую папку репозитория. В меню **Терминал → Запустить задачу…** выберите «Спектр · запуск» или «Автопульс · запуск». Там же есть задачи для тестов. Для перехода к определению метода по F12 установите C# Dev Kit.
- **Visual Studio 2026.** Откройте нужный файл `.slnx` из таблицы. Назначьте проект с окончанием `.Desktop` запускаемым и нажмите F5.

Из терминала в корне репозитория можно запустить любую программу отдельной командой.

```sh
dotnet run --project src/Spektr.Desktop
dotnet run --project AutoPulse/src/AutoPulse.Desktop
```

## Если на Mac VS Code не находит dotnet

В приложении «Терминал» выполните `dotnet --list-sdks`. Для проектов нужна строка с версией `10.0.xxx`. Если команда недоступна, проверьте также `/usr/local/share/dotnet/dotnet --list-sdks`. Задачи VS Code для macOS сами проверяют этот путь, Homebrew и пользовательскую папку `.dotnet`.

Если SDK 10 отсутствует, установите [SDK .NET 10 для macOS](https://dotnet.microsoft.com/download/dotnet/10.0) и полностью перезапустите VS Code через ⌘Q. В меню Apple → «Об этом Mac» можно узнать тип процессора. Для Apple M выбирайте Arm64, для Intel — x64.

## Как найти нужный код

У «Спектра» исходники лежат в `src`, у «Автопульса» — в `AutoPulse/src`. В обоих проектах одинаковые роли каталогов.

| Задача | Спектр | Автопульс |
| --- | --- | --- |
| Найти кнопку по надписи или изменить расположение блоков | [Главное окно](src/Spektr.Desktop/MainWindow.axaml) | [Главное окно](AutoPulse/src/AutoPulse.Desktop/MainWindow.axaml) |
| Посмотреть, что происходит после нажатия кнопки | [Обработчики](src/Spektr.Desktop/MainWindow.axaml.cs) | [Обработчики](AutoPulse/src/AutoPulse.Desktop/MainWindow.axaml.cs) |
| Изменить форму ввода | [Строки цветовых точек](src/Spektr.Desktop/MainWindow.Stops.cs) | [Формы записей и регламента](AutoPulse/src/AutoPulse.Desktop/JournalDialogs.cs) |
| Разобраться с данными и проверками | [Градиент и его точки](src/Spektr.Core/Gradient.cs) | [Журнал, записи и регламент](AutoPulse/src/AutoPulse.Core/Journal.cs) |
| Найти основные вычисления | [Контраст](src/Spektr.Core/ColorSample.cs) · [Смешивание RGB](src/Spektr.Core/RgbColor.cs) | [Прогноз](AutoPulse/src/AutoPulse.Core/Forecast.cs) · [Расходы](AutoPulse/src/AutoPulse.Core/ExpenseReport.cs) |
| Изменить вывод результата | [Предпросмотр](src/Spektr.Desktop/GradientSurface.cs) · [Экспорт](src/Spektr.Core/GradientExport.cs) | [Прогноз и журнал](AutoPulse/src/AutoPulse.Desktop/MainWindow.Views.cs) · [Отчёт](AutoPulse/src/AutoPulse.Desktop/MainWindow.Expenses.cs) |
| Посмотреть, что сохраняется в JSON | [Файл градиента](src/Spektr.Core/GradientFile.cs) | [Файл журнала](AutoPulse/src/AutoPulse.Core/JournalFile.cs) |
| Разобрать командную строку | [Команды](src/Spektr.Cli/Program.cs) · [Ноутбук](examples/cli-demo.ipynb) | [Команды](AutoPulse/src/AutoPulse.Cli/Program.cs) · [Ноутбук](AutoPulse/examples/cli-demo.ipynb) |
| Проверить примеры и граничные случаи | [Тесты Спектра](tests/Spektr.Tests) | [Тесты Автопульса](AutoPulse/tests/AutoPulse.Tests) |

**Как читать файлы окна.** Найдите в `MainWindow.axaml` текст нужной кнопки. Значение атрибута `Click` — имя метода. Найдите его через Ctrl+Shift+F. Файлы `MainWindow.*.cs` содержат части одного класса `MainWindow`. Слово `partial` позволяет разнести обработчики, работу с файлами и вывод данных по отдельным файлам.

