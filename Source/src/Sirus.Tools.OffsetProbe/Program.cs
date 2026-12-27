using System.Text;
using Sirus.Tools.OffsetProbe;

Console.OutputEncoding = Encoding.UTF8;
return ProbeCommand.Run(args, Console.Out, Console.Error);
