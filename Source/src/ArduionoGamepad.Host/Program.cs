using System.Globalization;
using System.Text;
using ArduionoGamepad.Core.Host;
using ArduionoGamepad.Core.Input;
using ArduionoGamepad.Core.Logic;
using ArduionoGamepad.Core.Model;
using ArduionoGamepad.Core.Readers;
using ArduionoGamepad.Host;

// Вход в консольный стенд. Аргументы определяют выбор профиля, пробной рыбалки или общего технического теста.
Console.OutputEncoding = Encoding.UTF8;
CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("ru-RU");
Console.WriteLine("ArduionoGamepad 5.4.8 · Демо · Локальный консольный стенд");
Console.WriteLine("Тестовые снимки и события в памяти. Нет подключения к игре или устройству.");

const string usage = "ArduionoGamepad.Host.exe [--demo [--seconds 1..3600]]\n" +
    "ArduionoGamepad.Host.exe --fishing [--help] — пробный сеанс рыбалки\n" +
    "ArduionoGamepad.Host.exe --profiles [mining|herbalism|fishing] [--character ИМЯ] [--profile 1|2] [--toggle 1..4]\n" +
    "Без аргументов — управление с клавиатуры.";
if (args is ["--profiles", ..])
    return ProfileConsole.Run(args[1..]);
if (args is ["--fishing", ..])
    return FishingConsole.Run(args[1..]);
if (args is ["--help"] or ["-h"] || (args.Length == 0 && Console.IsInputRedirected))
{
    Console.WriteLine(usage);
    return 0;
}
int seconds = 10;
if (args.Length > 0 && args is not ["--demo"] &&
    (args is not ["--demo", "--seconds", var duration] ||
     !int.TryParse(duration, NumberStyles.None, CultureInfo.InvariantCulture, out seconds)
     || seconds is < 1 or > 3600))
{
    Console.Error.WriteLine(usage);
    return 2;
}

using var exit = new CancellationTokenSource();
ConsoleCancelEventHandler interrupt = (_, e) => { e.Cancel = true; exit.Cancel(); };
Console.CancelKeyPress += interrupt;
bool hasConsole = !Console.IsInputRedirected;
bool originalControlMode = hasConsole && Console.TreatControlCAsInput;
// Стенд работает с одним заданным примером. Метки времени обновляет его учебный источник.
var sample = new WorldSnapshot(new WoWGuid(1), default, 0, 82, 100, 50, 100, default,
    false, 0, false, 0, false, [], new Dictionary<int, int>(), 0);
var simulator = new SimulatedSink();
var host = new BotHost(new SimulatedWorldReader(sample, TimeProvider.System),
    new IntentPlanner([new Intent(new HidKey(1000), IntentKind.KeyDown, 1, "Демо")]),
    new IntentValidator(), simulator);

// Сводка показывает активное время и паузы отдельно, поэтому их можно сверить с журналом.
void Report(DemoRunReport result)
{
    var report = result.Totals;
    Console.WriteLine($"Итог сеанса · Демо · {result.Session.Reason}");
    Console.WriteLine($"Работа {result.Session.Active.TotalSeconds:F2} с · Пауза {result.Session.Paused.TotalSeconds:F2} с");
    Console.WriteLine($"Снимков {report.Snapshots} · " +
        $"Частота {report.Frequency:F2} Гц · Планов {report.Plans} · Событий {report.Events}");
    Console.WriteLine($"Сбросов по тайм-ауту {report.Timeouts} · Удержаний после остановки {simulator.HeldCount}");
}

try
{
    if (hasConsole)
        Console.TreatControlCAsInput = true;
    if (args.Length == 0)
        await InteractiveAsync(host, Report, exit.Token);
    else
    {
        Console.WriteLine($"Работает · {seconds} с · Ctrl+C или Esc для остановки");
        using var timed = CancellationTokenSource.CreateLinkedTokenSource(exit.Token);
        timed.CancelAfter(TimeSpan.FromSeconds(seconds));
        var run = host.RunAsync(timed.Token);
        try
        {
            while (hasConsole && !run.IsCompleted)
            {
                if (Console.KeyAvailable && IsExitKey(Console.ReadKey(intercept: true)))
                {
                    exit.Cancel();
                    break;
                }
                await Task.WhenAny(run, Task.Delay(50));
            }
        }
        finally
        {
            if (hasConsole && !run.IsCompleted)
                timed.Cancel();
            var last = await run;
            Report(new DemoRun(TimeProvider.System).Stop(last, exit.IsCancellationRequested
                ? "Остановлено пользователем" : "Истёк лимит времени"));
        }
        Console.WriteLine("Остановлено");
    }
    return 0;
}
catch (Exception error)
{
    Console.Error.WriteLine($"Сеанс прерван. {error.Message}");
    return 1;
}
finally
{
    Console.CancelKeyPress -= interrupt;
    if (hasConsole)
        Console.TreatControlCAsInput = originalControlMode;
}

// Одинаково обрабатываем выход из меню и прерывание с клавиатуры.
static bool IsExitKey(ConsoleKeyInfo key) =>
    key.Key == ConsoleKey.Escape || key.KeyChar == '\u0003' ||
    (key.Key == ConsoleKey.C && key.Modifiers.HasFlag(ConsoleModifiers.Control));

// Один сеанс может состоять из нескольких отрезков работы. Между ними остаётся общий журнал.
static async Task InteractiveAsync(BotHost host, Action<DemoRunReport> report, CancellationToken ct)
{
    Console.WriteLine("Enter — запуск · Пробел — пауза или продолжение · S/Ы — стоп · Esc — выход");
    const string stopped = "Остановлено · F/А — пробная рыбалка · P/З — профили и настройки";
    Console.WriteLine(stopped);
    DemoRun? session = null;
    CancellationTokenSource? segment = null;
    Task<SessionReport>? running = null;

    // Дожидаемся завершения отрезка до следующего запуска, чтобы счётчики не пересекались.
    async Task<SessionReport?> EndSegment()
    {
        if (running is null)
            return null;
        var completion = running;
        running = null;
        try
        {
            segment!.Cancel();
            return await completion;
        }
        finally
        {
            segment!.Dispose();
            segment = null;
        }
    }

    // Остановка из паузы допустима даже без активного отрезка.
    async Task Finish(string reason)
    {
        if (session is null)
            return;
        var completed = session;
        session = null;
        var last = await EndSegment();
        if (last is not null || completed.State == SessionState.Paused)
            report(completed.Stop(last, reason));
        Console.WriteLine(stopped);
    }

    try
    {
        while (!ct.IsCancellationRequested)
        {
            if (running?.IsCompleted == true)
            {
                await Finish(ct.IsCancellationRequested ? "Остановлено пользователем" : "Сеанс завершён");
                break;
            }
            if (!Console.KeyAvailable)
            {
                await Task.Delay(50);
                continue;
            }
            var input = Console.ReadKey(intercept: true);
            var key = input.KeyChar is 's' or 'S' or 'ы' or 'Ы' ? ConsoleKey.S : input.Key;
            if (IsExitKey(input))
                break;
            if (session is null && (key == ConsoleKey.F || input.KeyChar is 'f' or 'F' or 'а' or 'А'))
            {
                FishingConsole.Run([]);
                Console.WriteLine(stopped);
                continue;
            }
            if (session is null &&
                (key == ConsoleKey.P || input.KeyChar is 'p' or 'P' or 'з' or 'З'))
            {
                if (!ProfileConsole.Edit())
                    break;
                Console.WriteLine(stopped);
                continue;
            }
            if (key == ConsoleKey.S)
            {
                await Finish("Остановлено пользователем");
                continue;
            }
            if (key == ConsoleKey.Enter && session is null)
                session = new DemoRun(TimeProvider.System);
            else if (key == ConsoleKey.Spacebar && session?.State == SessionState.Paused)
                session.Resume();
            else if (key == ConsoleKey.Spacebar && session?.State == SessionState.Running)
            {
                session.Pause((await EndSegment())!);
                Console.WriteLine("На паузе · Пробел — продолжить · S/Ы — стоп");
                continue;
            }
            else
                continue;
            segment = CancellationTokenSource.CreateLinkedTokenSource(ct);
            running = host.RunAsync(segment.Token);
            Console.WriteLine("Работает · Демо");
        }
    }
    finally
    {
        await Finish("Остановлено пользователем");
    }
}
