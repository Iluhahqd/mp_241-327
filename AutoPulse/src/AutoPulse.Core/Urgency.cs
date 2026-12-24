using System.Text.Json;

namespace AutoPulse.Core;

public record Symptom(string Category, string SymptomName, string Question, string Part, bool Critical,
    string Reason, string Action, string Source, string Url);

public record Advice(string Level, string Reason, string Action, bool Critical);

public static class Urgency
{
    public static readonly IReadOnlyList<Symptom> Rules = ReadRules();

    private static Symptom[] ReadRules()
    {
        using var stream = typeof(Urgency).Assembly.GetManifestResourceStream("AutoPulse.Core.urgency.json")!;
        return JsonSerializer.Deserialize<Symptom[]>(stream, new JsonSerializerOptions(JsonSerializerDefaults.Web)
            { RespectRequiredConstructorParameters = true })!;
    }

    public const string DangerQuestion =
        "Есть дым, запах топлива, красное предупреждение, потеря управления или ухудшение торможения?";
    public const string Stop =
        "Если вы в пути, остановитесь, как только это станет безопасно. Не продолжайте поездку. Вызовите помощь.";

    public static Advice Evaluate(Symptom rule, bool? confirmed, bool? danger)
    {
        if (danger == true)
            return new Advice("Критично", "Есть признаки непосредственной опасности.",
                Stop + " При угрозе жизни обратитесь в экстренные службы.", true);

        if (confirmed == true && rule.Critical)
            return new Advice("Критично", rule.Reason, Stop + " " + rule.Action, true);

        if (confirmed != true || danger is null)
            return new Advice("Недостаточно данных", "Нельзя исключить опасную неисправность.", Stop, true);

        return new Advice("Проверка до поездки", rule.Reason,
            "Останьтесь в безопасном месте до проверки. " + rule.Action, false);
    }
}
