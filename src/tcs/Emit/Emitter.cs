using Code;
using Il;

namespace Emit;

// Il.Program to Code.Module. What becomes of a function follows from its IL and from the types it names, and from nothing else.
static class Emitter
{
    public static Module Emit(Program program) => new Module
    {
        Files = program.Files,
        Types = program.Types,
        Statics = program.Statics,
        StaticOrder = program.StaticOrder,
        Functions = program.Functions.Select(function => RegisterPlanner.Plan(FunctionEmitter.Emit(function, program.Types))),
        Externals = program.Externals,
        Games = program.Games,
        Main = program.Main,
    };
}
