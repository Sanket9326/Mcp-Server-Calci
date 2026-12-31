using System.Globalization;
using System.Text.Json.Nodes;

namespace CalculatorMcpServer.Calculator;

/// <summary>A single MCP tool: metadata plus the function that runs it.</summary>
public sealed record ToolDefinition(
    string Name,
    string Description,
    JsonObject InputSchema,
    Func<JsonObject, string> Execute);

/// <summary>Registry of every calculator tool exposed over MCP.</summary>
public static class CalculatorTools
{
    public static IReadOnlyList<ToolDefinition> All { get; } = Build();

    public static ToolDefinition? Find(string name) => All.FirstOrDefault(t => t.Name == name);

    private static List<ToolDefinition> Build() =>
    [
        // --- Basic arithmetic ---
        Binary("add", "Add two numbers (a + b).", (a, b) => a + b),
        Binary("subtract", "Subtract b from a (a - b).", (a, b) => a - b),
        Binary("multiply", "Multiply two numbers (a * b).", (a, b) => a * b),
        Binary("divide", "Divide a by b (a / b). Fails if b is 0.", (a, b) =>
            b == 0 ? throw new DivideByZeroException("Division by zero.") : a / b),
        Binary("modulo", "Remainder of a divided by b (a % b). Fails if b is 0.", (a, b) =>
            b == 0 ? throw new DivideByZeroException("Modulo by zero.") : a % b),
        Binary("power", "Raise base a to the exponent b (a ^ b).", Math.Pow),

        // --- Single-number functions ---
        Unary("sqrt", "Square root of a number. Must be >= 0.", x =>
            x < 0 ? throw new ArgumentException("sqrt of a negative number.") : Math.Sqrt(x)),
        Unary("abs", "Absolute value of a number.", Math.Abs),
        Unary("square", "Square of a number (x * x).", x => x * x),
        Unary("cube", "Cube of a number (x * x * x).", x => x * x * x),
        Unary("negate", "Negate a number (-x).", x => -x),
        Unary("floor", "Largest integer <= x.", Math.Floor),
        Unary("ceil", "Smallest integer >= x.", Math.Ceiling),
        Unary("factorial", "Factorial of a whole number between 0 and 170.", x =>
        {
            if (x < 0 || x > 170 || x != Math.Floor(x))
                throw new ArgumentException("factorial requires a whole number between 0 and 170.");
            double r = 1;
            for (var i = 2; i <= (int)x; i++) r *= i;
            return r;
        }),
        Unary("ln", "Natural logarithm (base e). Must be > 0.", x =>
            x <= 0 ? throw new ArgumentException("ln requires a positive number.") : Math.Log(x)),
        Unary("log10", "Base-10 logarithm. Must be > 0.", x =>
            x <= 0 ? throw new ArgumentException("log10 requires a positive number.") : Math.Log10(x)),
        Unary("sin", "Sine of an angle in degrees.", x => Math.Sin(x * Math.PI / 180)),
        Unary("cos", "Cosine of an angle in degrees.", x => Math.Cos(x * Math.PI / 180)),
        Unary("tan", "Tangent of an angle in degrees.", x => Math.Tan(x * Math.PI / 180)),

        // --- Rounding / percentages ---
        new ToolDefinition("round", "Round a number to a number of decimal places (default 0).",
            Optional(Schema(("value", "number", "Number to round."), ("decimals", "integer", "Decimal places, 0-15 (default 0).")), "decimals"),
            args =>
            {
                var v = Num(args, "value");
                var d = args.ContainsKey("decimals") ? (int)Num(args, "decimals") : 0;
                if (d is < 0 or > 15) throw new ArgumentException("decimals must be between 0 and 15.");
                return Fmt(Math.Round(v, d, MidpointRounding.AwayFromZero));
            }),
        Binary("percentage", "Compute p percent of value (value * p / 100). Params: a = value, b = percent.",
            (a, b) => a * b / 100),
        Binary("percent_change", "Percent change from a (old) to b (new): (b - a) / a * 100.", (a, b) =>
            a == 0 ? throw new DivideByZeroException("Old value cannot be 0.") : (b - a) / a * 100),

        // --- Integer helpers ---
        Binary("gcd", "Greatest common divisor of two whole numbers.", (a, b) =>
        {
            var (x, y) = (WholeAbs(a), WholeAbs(b));
            while (y != 0) (x, y) = (y, x % y);
            return x;
        }),
        Binary("lcm", "Least common multiple of two whole numbers.", (a, b) =>
        {
            var (x, y) = (WholeAbs(a), WholeAbs(b));
            if (x == 0 || y == 0) return 0;
            var (g, h) = (x, y);
            while (h != 0) (g, h) = (h, g % h);
            return x / g * y;
        }),

        // --- Statistics over a list ---
        List("sum", "Sum of a list of numbers.", v => v.Sum()),
        List("average", "Arithmetic mean of a list of numbers.", v => v.Average()),
        List("min", "Smallest number in a list.", v => v.Min()),
        List("max", "Largest number in a list.", v => v.Max()),
        List("median", "Median of a list of numbers.", v =>
        {
            var s = v.Order().ToArray();
            var m = s.Length / 2;
            return s.Length % 2 == 1 ? s[m] : (s[m - 1] + s[m]) / 2;
        }),

        // --- Free-form expression ---
        new ToolDefinition("evaluate",
            "Evaluate an arithmetic expression, e.g. \"(2 + 3) * 4 ^ 2 / sqrt(16)\". " +
            "Supports + - * / % ^, parentheses, pi, e and sqrt/abs/sin/cos/tan/ln/log/floor/ceil/round.",
            Schema(("expression", "string", "The expression to evaluate.")),
            args => Fmt(ExpressionEvaluator.Evaluate(Str(args, "expression")))),
    ];

    // ---------- builders ----------

    private static ToolDefinition Binary(string name, string desc, Func<double, double, double> op) =>
        new(name, desc,
            Schema(("a", "number", "First number."), ("b", "number", "Second number.")),
            args => Fmt(op(Num(args, "a"), Num(args, "b"))));

    private static ToolDefinition Unary(string name, string desc, Func<double, double> op) =>
        new(name, desc,
            Schema(("x", "number", "The number.")),
            args => Fmt(op(Num(args, "x"))));

    private static ToolDefinition List(string name, string desc, Func<double[], double> op) =>
        new(name, desc,
            new JsonObject
            {
                ["type"] = "object",
                ["properties"] = new JsonObject
                {
                    ["numbers"] = new JsonObject
                    {
                        ["type"] = "array",
                        ["items"] = new JsonObject { ["type"] = "number" },
                        ["minItems"] = 1,
                        ["description"] = "List of numbers (at least one)."
                    }
                },
                ["required"] = new JsonArray("numbers")
            },
            args =>
            {
                if (args["numbers"] is not JsonArray arr || arr.Count == 0)
                    throw new ArgumentException("'numbers' must be a non-empty array.");
                var values = arr.Select(n => ToDouble(n, "numbers")).ToArray();
                return Fmt(op(values));
            });

    private static JsonObject Optional(JsonObject schema, string name)
    {
        var required = (JsonArray)schema["required"]!;
        var item = required.FirstOrDefault(n => n!.GetValue<string>() == name);
        if (item is not null) required.Remove(item);
        return schema;
    }

    private static JsonObject Schema(params (string Name, string Type, string Desc)[] props)
    {
        var properties = new JsonObject();
        var required = new JsonArray();
        foreach (var (name, type, desc) in props)
        {
            properties[name] = new JsonObject { ["type"] = type, ["description"] = desc };
            required.Add(name);
        }
        return new JsonObject { ["type"] = "object", ["properties"] = properties, ["required"] = required };
    }

    // ---------- argument helpers ----------

    private static double Num(JsonObject args, string key)
    {
        if (!args.TryGetPropertyValue(key, out var node) || node is null)
            throw new ArgumentException($"Missing required argument '{key}'.");
        return ToDouble(node, key);
    }

    private static string Str(JsonObject args, string key) =>
        args[key]?.GetValue<string>() ?? throw new ArgumentException($"Missing required argument '{key}'.");

    private static double ToDouble(JsonNode? node, string key)
    {
        try
        {
            var v = node!.GetValue<double>();
            if (double.IsNaN(v) || double.IsInfinity(v)) throw new ArgumentException($"'{key}' is not a finite number.");
            return v;
        }
        catch (Exception ex) when (ex is InvalidOperationException or FormatException or NullReferenceException)
        {
            throw new ArgumentException($"Argument '{key}' must be a number.");
        }
    }

    private static double WholeAbs(double v)
    {
        if (v != Math.Floor(v)) throw new ArgumentException("Arguments must be whole numbers.");
        return Math.Abs(v);
    }

    private static string Fmt(double v)
    {
        if (double.IsNaN(v) || double.IsInfinity(v)) throw new ArithmeticException("Result is not a finite number.");
        return v.ToString("R", CultureInfo.InvariantCulture);
    }
}
