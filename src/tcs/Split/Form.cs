namespace Split;

// The forms that a stage is written in. A GPU takes one of them.
enum Form { Spirv, Wgsl, Msl, Hlsl }

// The text that a stage is handed over in:
//
//   //tcs <how many rows of four its block of slots has> <1 if it reads the words, else 0> <how many textures> <how many lists>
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
        List<string> pieces = [$"//tcs {stage.Block()} {(stage.HasWords() ? 1 : 0)} {stage.Textures.Count} {stage.Lists.Count}\n"];
        foreach (var form in forms) pieces.Add($"//{NameOf(form)}\n{Written(stage, found, form)}\n");
        return pieces.Join("");
    }

    // A number that stands for the text, so that lub knows a stage without going through it. It is a hash of 31 bits, so there is one chance in 2^31 that an
    // edit gives the number of the text before it. It is below 0, as the number of a file is: then it stands for the same text also when the game begins
    // anew (src/versions.h).
    public static int VersionOf(string text)
    {
        // FNV-1a
        var number = -2128831035;
        foreach (var one in text.Utf8()) number = (number ^ one) * 16777619;
        return number | int.MinValue;
    }

    // The name that the engine knows the shader of a stage by. It comes from the text alone, so the same stage is one shader wherever it is written. With
    // the version it is two hashes of the text that share nothing: 63 bits together.
    public static string KeyOf(string text)
    {
        var number = 0;
        foreach (var one in text.Utf8()) number = number * 1000003 + one;
        return $"{VersionOf(text)} {number}";
    }

    static string Written(Stage stage, Found found, Form form) => form switch
    {
        Form.Spirv => new SpirvWriter { Stage = stage, Found = found }.Write(),
        Form.Wgsl or Form.Msl or Form.Hlsl => new TextWriter { Form = form, Stage = stage, Found = found }.Write(),
    };
}
