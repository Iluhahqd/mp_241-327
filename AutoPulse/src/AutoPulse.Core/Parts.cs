namespace AutoPulse.Core;

public record Part(string Key, string Name, string Location, string Purpose)
{
    public bool InCabin => Key is "dash" or "seats" or "steering" or "console" or "trimL" or "trimR"
        or "seatL" or "seatR" or "insideMirror" or "floor";
}

public static class Parts
{
    public static readonly Part[] All =
    [
        new("hood", "Капот", "Передняя часть", "Закрывает моторный отсек и даёт доступ для обслуживания."),
        new("roof", "Крыша", "Над салоном", "Защищает салон и связывает стойки кузова."),
        new("trunk", "Крышка багажника", "Сзади", "Обеспечивает доступ к багажному отделению."),
        new("nose", "Передний бампер", "Передняя часть", "Защищает переднюю часть и направляет воздух к радиатору."),
        new("tail", "Задний бампер", "Задняя часть", "Защищает нижнюю часть кузова."),
        new("windshield", "Лобовое стекло", "Перед салоном", "Обеспечивает обзор дороги и защищает от ветра."),
        new("backGlass", "Заднее стекло", "За салоном", "Обеспечивает обзор назад."),
        new("frunk", "Передний багажник", "Под капотом", "Дополнительное место для багажа в передней части электромобиля."),
        new("serviceBay", "Сервисный отсек", "Под капотом", "Открывает доступ к обслуживаемым узлам электромобиля."),
        .. Side("L", "слева", "левое", "левый", "левая"),
        .. Side("R", "справа", "правое", "правый", "правая"),
        new("engine", "Двигатель", "Под капотом", "Передаёт крутящий момент трансмиссии."),
        new("steering", "Руль", "Перед водителем", "Задаёт направление движения."),
        new("dash", "Приборная панель", "Перед водителем", "Показывает параметры автомобиля и предупреждения."),
        new("seats", "Задние сиденья", "Второй ряд", "Поддерживают пассажиров заднего ряда."),
        new("seatL", "Водительское сиденье", "Впереди слева", "Позволяет настроить посадку за рулём."),
        new("seatR", "Пассажирское сиденье", "Впереди справа", "Поддерживает переднего пассажира."),
        new("insideMirror", "Салонное зеркало", "Над приборной панелью", "Помогает следить за дорогой позади автомобиля."),
        new("floor", "Пол салона", "Под сиденьями", "Служит основанием для сидений и напольного покрытия."),
        new("cargo", "Багажное отделение", "Под крышкой багажника", "Вмещает и удерживает багаж."),
        new("badge", "Передняя эмблема", "Спереди по центру", "Обозначает марку автомобиля."),
        new("grille", "Решётка радиатора", "Спереди", "Закрывает воздухозаборник и защищает элементы охлаждения."),
        new("plateF", "Передний номер", "Спереди", "Регистрационный знак и его крепление."),
        new("plateB", "Задний номер", "Сзади", "Регистрационный знак и его крепление."),
        new("wipers", "Стеклоочиститель", "У кромки стекла", "Убирает воду и грязь со стекла."),
        new("console", "Центральная консоль", "Между передними сиденьями", "Объединяет органы управления."),
        new("trimL", "Левые дверные карты", "В салоне слева", "Закрывают механизмы дверей."),
        new("trimR", "Правые дверные карты", "В салоне справа", "Закрывают механизмы дверей.")
    ];

    private static IEnumerable<Part> Side(string key, string side, string neuter, string masculine, string feminine)
    {
        var front = "Спереди " + side;
        var rear = "Сзади " + side;
        yield return new("quarter" + key, "Неподвижное боковое стекло " + neuter, rear, "Улучшает обзор за задней дверью.");
        yield return new("light" + key, "Фара " + feminine, front, "Освещает дорогу в темноте.");
        yield return new("lamp" + key, "Задний " + masculine + " фонарь", rear, "Обозначает габарит и предупреждает о торможении.");
        yield return new("mirror" + key, "Зеркало " + neuter, front, "Помогает контролировать соседнюю полосу.");
        yield return new("sill" + key, "Порог " + masculine, "Под дверями " + side, "Защищает нижнюю кромку дверного проёма.");
        yield return new("fog" + key, "Противотуманная фара " + feminine, front, "Освещает дорогу под основным световым пучком.");
        foreach (var isFront in new[] { true, false })
        {
            var suffix = (isFront ? "F" : "B") + key;
            var location = isFront ? front : rear;
            var prefix = (isFront ? "Переднее " : "Заднее ") + neuter;
            yield return new("door" + suffix, (isFront ? "Передняя " : "Задняя ") + feminine + " дверь", location, "Обеспечивает доступ в салон.");
            yield return new("glass" + suffix, prefix + " стекло", location, "Обеспечивает боковой обзор.");
            yield return new("wing" + suffix, prefix + " крыло", location, "Закрывает колёсную арку.");
            var row = isFront ? "передней" : "задней";
            var hand = key == "L" ? "левой" : "правой";
            yield return new("handle" + suffix, $"Ручка {row} {hand} двери", location, "Позволяет открыть дверь снаружи.");
            yield return new("rim" + suffix, $"Диск {(isFront ? "переднего" : "заднего")} {(key == "L" ? "левого" : "правого")} колеса", location, "Соединяет шину со ступицей.");
            yield return new("wheel" + suffix, prefix + " колесо", location, "Передаёт силы разгона, торможения и поворота на дорогу.");
        }
    }

    private static readonly Dictionary<string, Part> Index = All.ToDictionary(p => p.Key);
    public static Part Get(string key) => key is not null && Index.TryGetValue(key, out var part)
        ? part : throw new ArgumentException("Неизвестная деталь автомобиля.");

    public static Uri Search(Journal journal, string key, int site, string? service = null)
    {
        var part = Get(key);
        var query = string.Join(" ", new[] { service, part.Name, journal.Car, journal.Garage.Year?.ToString() }
            .Where(s => !string.IsNullOrWhiteSpace(s)));
        var prefix = site switch
        {
            0 => "https://www.avito.ru/rossiya?q=",
            1 => "https://www.ozon.ru/search/?text=",
            2 => "https://market.yandex.ru/search?text=",
            3 => "https://yandex.ru/search/?text=",
            _ => throw new ArgumentException("Выберите площадку.")
        };
        return new Uri(prefix + Uri.EscapeDataString(query));
    }
}
