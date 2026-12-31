namespace Split;

// The forms that a stage is written in. A GPU takes one of them.
enum Form { Spirv, Wgsl, Msl, Hlsl }

// The text that a stage is handed over in:
//
//   //tcs <1 if it reads the words, else 0> <how many textures> <how many lists>
//   //spirv
//   <the module in hexadecimal digits>
//   //wgsl
//   <the module>
//
// The first line says what it reads. Behind it stands one section for each form that was asked for, in the order in which they were asked for. A
// section begins with a line that is // and the name of the form. No other line begins with //.
static class StageText
{
    static readonly List<Form> every = [Form.Spirv, Form.Wgsl, Form.Msl, Form.Hlsl];

    public static string NameOf(Form form) => form switch { Form.Spirv => "spirv", Form.Wgsl => "wgsl", Form.Msl => "msl", Form.Hlsl => "hlsl" };

    public static Form? FormOrNull(string name) => every.FirstOrNull(form => NameOf(form) == name);

    // As the usage of a command says it: spirv|...
    public static string Names() => every.Select(form => NameOf(form)).Join("|");

    public static string Write(Stage stage, Found found, List<Form> forms)
    {
        List<string> pieces = [$"//tcs {(stage.HasWords() ? 1 : 0)} {stage.Textures.Count} {stage.Lists.Count}\n"];
        foreach (var form in forms) pieces.Add($"//{NameOf(form)}\n{Written(stage, found, form)}\n");
        return pieces.Join("");
    }

    static string Written(Stage stage, Found found, Form form) => form switch
    {
        Form.Spirv => new SpirvWriter { Stage = stage, Found = found }.Write(),
        Form.Wgsl or Form.Msl or Form.Hlsl => new TextWriter { Form = form, Stage = stage, Found = found }.Write(),
    };
}
