using System.Text;
using ArduionoGamepad.Tools.OffsetProbe;

// Вход в диагностическую консоль. Код завершения и сообщения формируются в ProbeCommand.
Console.OutputEncoding = Encoding.UTF8;
// Передаём код результата оболочке. Это позволяет различить отсутствие данных и ошибку формата.
return ProbeCommand.Run(args, Console.Out, Console.Error);
