using Code;
using Il;

namespace Emit;

static class Emitter
{
    public static Routine Emit(Function function) => RegisterPlanner.Plan(FunctionEmitter.Emit(function));

    // The program with these routines in the places of its functions.
    public static Module Join(Program program, List<Routine> routines) => new Module
    {
        Files = program.Files,
        Types = program.Types,
        Statics = program.Statics,
        StaticOrder = program.StaticOrder,
        Functions = routines,
        Homes = program.Homes,
        Externals = program.Externals,
        Games = program.Games,
        Main = program.Main,
    };
}
