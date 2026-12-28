using System.Diagnostics.CodeAnalysis;

namespace ArduionoGamepad.Rotations;

// Общие проверки редактора и импорта. Здесь задаются пределы размеров и глубины дерева условий.

/// <summary>Единая проверка данных из редактора, локальной библиотеки и файлов переноса.</summary>
public static class RotationValidation
{
    /// <summary>Предел длины коротких названий в модели и полях формы.</summary>
    public const int NameLength = 64;
    /// <summary>Число пар персонаж и специализация в одной библиотеке.</summary>
    public const int MaxRoles = 128;
    /// <summary>Максимальное число ротаций в одной специализации.</summary>
    public const int MaxRotations = 100;
    /// <summary>Максимальное число строк по приоритету в одной ротации.</summary>
    public const int MaxRules = 128;
    /// <summary>Допустимая глубина вложенных условий.</summary>
    public const int MaxDepth = 6;
    /// <summary>Ограничение общего размера дерева в одном правиле.</summary>
    public const int MaxNodes = 64;

    /// <summary>Сверяет версию, уникальность профилей и выбранные индексы, включая пустые списки.</summary>
    public static void Check([NotNull] Library? library)
    {
        Require(library is { Version: 1 }, "Неизвестная версия библиотеки ротаций.");
        Require(!library.Profiles.IsDefaultOrEmpty && library.Profiles.Length <= MaxRoles &&
            (uint)library.Current < library.Profiles.Length, "Проверьте список персонажей и специализаций.");
        var scopes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in library.Profiles)
        {
            Require(item is not null, "Отсутствует специализация.");
            Text(item.Character, "Персонаж");
            Text(item.Spec, "Специализация");
            Require(scopes.Add(item.Character + "\n" + item.Spec), "Этот персонаж и специализация уже есть.");
            Require(!item.Rotations.IsDefault && item.Rotations.Length <= MaxRotations,
                $"Можно сохранить до {MaxRotations} ротаций на специализацию.");
            Require(item.Rotations.IsEmpty ? item.Selected == -1 : (uint)item.Selected < item.Rotations.Length,
                "Выбранная ротация отсутствует.");
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var rotation in item.Rotations)
            {
                Check(rotation);
                Require(names.Add(rotation.Name), "Ротация с таким названием уже есть. Укажите другое название.");
            }
        }
    }

    /// <summary>Проверяет заголовок, размер и каждую строку одной ротации.</summary>
    public static void Check([NotNull] Rotation? rotation)
    {
        Require(rotation is not null, "В файле нет ротации.");
        Text(rotation.Name, "Название ротации");
        Require(!rotation.Rules.IsDefault && rotation.Rules.Length <= MaxRules,
            $"В ротации может быть до {MaxRules} правил.");
        foreach (var rule in rotation.Rules)
            Check(rule);
    }

    /// <summary>Проверяет подпись способности, цель, условие и совместимость учебного эффекта.</summary>
    public static void Check([NotNull] Rule? rule)
    {
        Require(rule is not null && Enum.IsDefined(rule.Aim), "Выберите цель способности.");
        Text(rule.Ability, "Способность");
        Text(rule.Key, "Клавиша", 32);
        if (rule.Training is { } effect)
        {
            Require(Enum.IsDefined(effect.Kind), "Неизвестный эффект для демо.");
            Require(effect.Kind == TrainingKind.Damage ? effect.Damage is >= 1 and <= 100 : effect.Damage == 0,
                "Для урона задайте от 1 до 100% здоровья цели. У других эффектов урона нет.");
            Require(effect.Kind switch
            {
                TrainingKind.Guard => rule.Aim == Aim.Self,
                TrainingKind.Advice => true,
                _ => rule.Aim is Aim.Enemy or Aim.Current
            }, "Для защиты выберите себя, для урона и прерывания — противника или текущую цель.");
        }
        int count = 0;
        Visit(rule.When, 0, ref count);
    }

    // Счётчик общий для всего дерева, глубина передаётся отдельно каждой ветви.
    private static void Visit(Expression? node, int depth, ref int count)
    {
        Require(++count <= MaxNodes, $"Допустимо до {MaxNodes} условий и групп в одном правиле.");
        if (node is Group group)
        {
            Require(depth < MaxDepth, $"Допустимо до {MaxDepth} уровней групп.");
            Require(Enum.IsDefined(group.Join) && !group.Children.IsDefault, "Группа условий повреждена.");
            Require(!group.Children.IsEmpty || (depth == 0 && !group.Negated && group.Join == Join.All),
                "Добавьте условие в пустую группу или удалите её.");
            foreach (var child in group.Children)
                Visit(child, depth + 1, ref count);
            return;
        }
        if (node is not Test test || !Enum.IsDefined(test.Metric) || !Enum.IsDefined(test.Unit) ||
            !Enum.IsDefined(test.Operator))
            throw new InvalidDataException("Проверьте тип условия, объект и сравнение.");

        Require(!test.Metric.IsChoice() || test.Operator is Compare.Equal or Compare.NotEqual,
            "Для этого поля доступны только равно и не равно.");
        var field = test.Metric.Info();
        Require(field.Valid(test.Value), $"«{field.Label}» допускает значения от 0 до {field.Max}{field.Suffix}.");
        if (test.Metric.NeedsName())
            Text(test.Name, test.Metric == Metric.Ready ? "Название способности" : "Название эффекта");
        else
            Require(test.Name == "", "В этом условии не нужно название эффекта или способности.");
        Require(test.Metric.IsEffect() || test.Unit == Unit.Self, "Лишний объект эффекта.");
    }

    // Проверяем подписи до использования в списках и ключах.
    private static void Text(string? value, string label, int length = NameLength)
    {
        Require(value is { Length: > 0 } && value.Length <= length && value == value.Trim() &&
            !value.Any(char.IsControl) && value.IsNormalized(),
            $"«{label}» — от 1 до {length} символов без пробелов по краям и управляющих знаков.");
    }

    // Одинаково передаём ошибку проверки в редактор и импорт.
    private static void Require([DoesNotReturnIf(false)] bool valid, string error)
    {
        if (!valid)
            throw new InvalidDataException(error);
    }
}
