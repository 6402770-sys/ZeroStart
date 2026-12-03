namespace ZeroStart.Core.Calc;

internal sealed class CalcException : Exception;

/// <summary>Valor intermedio. Amount está expresado en su propia unidad (no en la base).</summary>
internal readonly record struct Value(double Amount, UnitDef? Unit = null, bool IsPercent = false, bool IsNumLit = false);

/// <summary>Resultado de analizar una expresión: valor + destino opcional de conversión.</summary>
internal readonly record struct Outcome(Value Value, UnitDef? TargetUnit, int TargetBase);

/// <summary>
/// Parser descendente recursivo que evalúa mientras analiza (sin AST). Precedencia de menor a mayor:
/// conversión (to/in/a/en) &lt; + - &lt; * / mod &lt; unario +- &lt; ^ (asoc. derecha) &lt; postfijos (! %).
/// </summary>
internal sealed class Parser(List<Token> tokens)
{
    private const int MaxDepth = 64;

    private int _p;
    private int _depth;

    /// <summary>Hubo operador binario, función, factorial o conversión (el % solo no cuenta).</summary>
    public bool HasOperator { get; private set; }
    /// <summary>Hubo al menos un número o constante.</summary>
    public bool HasDigitOrConstant { get; private set; }

    private Token Cur => tokens[_p];
    private Token PeekAt(int offset) => tokens[Math.Min(_p + offset, tokens.Count - 1)];
    private Token Next() { var t = tokens[_p]; if (t.Kind != TokenKind.End) _p++; return t; }

    private static CalcException Fail() => new();

    public Outcome Run()
    {
        var v = ParseAdditive();
        UnitDef? target = null;
        int targetBase = 0;

        if (Cur.Kind == TokenKind.Ident && IsKeyword(Cur.Text))
        {
            Cur.Role = TokenRole.Keyword;
            Next();
            HasOperator = true;
            if (Cur.Kind != TokenKind.Ident) throw Fail();
            targetBase = BaseOf(Cur.Text);
            if (targetBase != 0) Next();
            else
            {
                target = TryReadUnit(_p, out int consumed) ?? throw Fail();
                MarkUnitSlash(_p, consumed);
                _p += consumed;
            }
        }
        if (Cur.Kind != TokenKind.End) throw Fail();
        return new Outcome(v, target, targetBase);
    }

    private Value ParseAdditive()
    {
        if (++_depth > MaxDepth) throw Fail();
        var left = ParseMultiplicative();
        while (Cur.Kind is TokenKind.Plus or TokenKind.Minus)
        {
            bool sub = Next().Kind == TokenKind.Minus;
            var right = ParseMultiplicative();
            HasOperator = true;
            left = AddSub(left, right, sub);
        }
        _depth--;
        return left;
    }

    private Value ParseMultiplicative()
    {
        var left = ParseUnary();
        while (true)
        {
            var t = Cur;
            if (t.Kind == TokenKind.Star)
            {
                Next();
                HasOperator = true;
                left = Mul(left, ParseUnary());
            }
            else if (t.Kind == TokenKind.Slash)
            {
                Next();
                HasOperator = true;
                left = Div(left, ParseUnary());
            }
            else if (t.Kind == TokenKind.Ident && t.Text == "mod")
            {
                t.Role = TokenRole.Keyword;
                Next();
                HasOperator = true;
                left = Mod(left, ParseUnary());
            }
            else if (t.Kind == TokenKind.Percent)
            {
                // El postfijo declinó este %: es módulo binario ("10 % 3").
                t.Role = TokenRole.BinaryPercent;
                Next();
                HasOperator = true;
                left = Mod(left, ParseUnary());
            }
            else if (left.IsNumLit && (t.Kind == TokenKind.LParen || (t.Kind == TokenKind.Ident && IsConstant(t.Text))))
            {
                HasOperator = true;
                var r = Mul(left, ParseUnary());
                left = r with { IsNumLit = true };
            }
            else break;
        }
        return left;
    }

    private Value ParseUnary()
    {
        if (++_depth > MaxDepth) throw Fail();
        Value v;
        if (Cur.Kind == TokenKind.Minus) { Next(); var x = ParseUnary(); v = x with { Amount = -x.Amount }; }
        else if (Cur.Kind == TokenKind.Plus) { Next(); v = ParseUnary(); }
        else v = ParsePower();
        _depth--;
        return v;
    }

    private Value ParsePower()
    {
        var b = ParsePostfix();
        if (Cur.Kind != TokenKind.Caret) return b;
        Next();
        HasOperator = true;
        var e = ParseUnary(); // asociativa a derecha y admite exponente negativo: 2^-2
        if (b.Unit is not null || e.Unit is not null) throw Fail();
        return N(Math.Pow(b.Amount, e.Amount));
    }

    private Value ParsePostfix()
    {
        var v = ParsePrimary();
        while (true)
        {
            var t = Cur;
            if (t.Kind == TokenKind.Bang)
            {
                Next();
                HasOperator = true;
                v = Factorial(v);
            }
            else if (t.Kind == TokenKind.Percent && !StartsOperand(PeekAt(1)))
            {
                Next();
                if (v.Unit is not null || v.IsPercent) throw Fail();
                v = new Value(v.Amount / 100.0, null, IsPercent: true);
            }
            else break;
        }
        return v;
    }

    private static bool StartsOperand(Token t) =>
        t.Kind is TokenKind.Number or TokenKind.LParen
        || (t.Kind == TokenKind.Ident && (IsConstant(t.Text) || IsFunction(t.Text)));

    private Value ParsePrimary()
    {
        var t = Cur;
        switch (t.Kind)
        {
            case TokenKind.Number:
            {
                Next();
                HasDigitOrConstant = true;
                if (Cur.Kind == TokenKind.Ident)
                {
                    var u = TryReadUnit(_p, out int consumed);
                    // "10 in cm": "in" seguido de otro identificador (que no sea palabra de conversión) es la palabra clave.
                    if (u is not null && Cur.Text == "in" && PeekAt(1).Kind == TokenKind.Ident && !IsKeyword(PeekAt(1).Text))
                        u = null;
                    if (u is not null)
                    {
                        MarkUnitSlash(_p, consumed);
                        _p += consumed;
                        return new Value(t.Value, u);
                    }
                }
                return new Value(t.Value, null, false, IsNumLit: true);
            }
            case TokenKind.LParen:
            {
                Next();
                var v = ParseAdditive();
                if (Next().Kind != TokenKind.RParen) throw Fail();
                return v with { IsNumLit = false };
            }
            case TokenKind.Ident:
            {
                string name = t.Text;
                if (IsConstant(name))
                {
                    Next();
                    HasDigitOrConstant = true;
                    return new Value(ConstantValue(name));
                }
                if (IsFunction(name) && PeekAt(1).Kind == TokenKind.LParen)
                {
                    Next();
                    Next();
                    return ParseCall(name);
                }
                throw Fail();
            }
            default:
                throw Fail();
        }
    }

    private Value ParseCall(string name)
    {
        HasOperator = true;
        var args = new List<double>(2);
        while (true)
        {
            var a = ParseAdditive();
            if (a.Unit is not null) throw Fail();
            args.Add(a.Amount);
            var t = Next();
            if (t.Kind == TokenKind.Comma) continue;
            if (t.Kind == TokenKind.RParen) break;
            throw Fail();
        }
        return N(CallFunction(name, args));
    }

    // ---- unidades -----------------------------------------------------------------------------------------

    private static readonly HashSet<string> DegreeWords = ["°", "grados", "grado", "degrees", "degree", "deg"];

    /// <summary>Lee una unidad a partir de <paramref name="pos"/> (admite "km/h", "grados c", "°F"); null si no hay.</summary>
    private UnitDef? TryReadUnit(int pos, out int consumed)
    {
        consumed = 0;
        var t = tokens[pos];
        if (t.Kind != TokenKind.Ident) return null;
        var next = tokens[Math.Min(pos + 1, tokens.Count - 1)];

        if (DegreeWords.Contains(t.Text))
        {
            if (next.Kind == TokenKind.Ident && Units.Lookup(next.Text) is { Category: UnitCategory.Temperature } deg)
            {
                consumed = 2;
                return deg;
            }
            return null;
        }

        if (next.Kind == TokenKind.Slash && pos + 2 < tokens.Count && tokens[pos + 2].Kind == TokenKind.Ident
            && Units.Lookup(t.Text + "/" + tokens[pos + 2].Text) is { } compound)
        {
            consumed = 3;
            return compound;
        }

        if (t.Text == "min" && next.Kind == TokenKind.LParen) return null; // función min(...)
        var u = Units.Lookup(t.Text);
        if (u is not null) consumed = 1;
        return u;
    }

    private void MarkUnitSlash(int pos, int consumed)
    {
        if (consumed == 3) tokens[pos + 1].Role = TokenRole.UnitSlash;
    }

    private static bool IsKeyword(string s) => s is "to" or "in" or "a" or "en";

    private static int BaseOf(string s) => s switch
    {
        "hex" or "hexadecimal" => 16,
        "bin" or "binary" or "binario" => 2,
        "oct" or "octal" => 8,
        "dec" or "decimal" => 10,
        _ => 0,
    };

    // ---- aritmética ---------------------------------------------------------------------------------------

    private static Value N(double d)
    {
        if (!double.IsFinite(d)) throw Fail();
        return new Value(d);
    }

    private static Value AddSub(Value a, Value b, bool sub)
    {
        if (b.IsPercent) b = Mul(a, new Value(b.Amount)); // X ± Y% = X ± X·Y/100
        if (a.Unit is null && b.Unit is null)
        {
            double r = sub ? a.Amount - b.Amount : a.Amount + b.Amount;
            // Ruido de redondeo (0.1 + 0.2 - 0.3): si queda por debajo de 1e-15 relativo, es cero.
            if (Math.Abs(r) < 1e-15 * Math.Max(Math.Abs(a.Amount), Math.Abs(b.Amount))) r = 0;
            return N(r);
        }
        if (a.Unit is null || b.Unit is null) throw Fail();
        if (a.Unit.Category != b.Unit.Category || a.Unit.Category == UnitCategory.Temperature) throw Fail();
        double bv = ReferenceEquals(a.Unit, b.Unit) ? b.Amount : a.Unit.FromBase(b.Unit.ToBase(b.Amount));
        double res = sub ? a.Amount - bv : a.Amount + bv;
        if (!double.IsFinite(res)) throw Fail();
        return new Value(res, a.Unit);
    }

    private static Value Mul(Value a, Value b)
    {
        if (a.Unit is not null && b.Unit is not null) throw Fail();
        var u = a.Unit ?? b.Unit;
        if (u is { Category: UnitCategory.Temperature }) throw Fail();
        double r = a.Amount * b.Amount;
        if (!double.IsFinite(r)) throw Fail();
        return new Value(r, u);
    }

    private static Value Div(Value a, Value b)
    {
        if (b.Amount == 0) throw Fail();
        if (a.Unit is null && b.Unit is null) return N(a.Amount / b.Amount);
        if (b.Unit is null)
        {
            if (a.Unit!.Category == UnitCategory.Temperature) throw Fail();
            return new Value(a.Amount / b.Amount, a.Unit);
        }
        if (a.Unit is null) throw Fail();
        if (a.Unit.Category != b.Unit.Category || a.Unit.Category == UnitCategory.Temperature) throw Fail();
        return N(a.Unit.ToBase(a.Amount) / b.Unit.ToBase(b.Amount)); // razón sin unidad
    }

    private static Value Mod(Value a, Value b)
    {
        if (a.Unit is not null || b.Unit is not null || b.Amount == 0) throw Fail();
        return N(a.Amount % b.Amount);
    }

    private static Value Factorial(Value v)
    {
        double d = v.Amount;
        if (v.Unit is not null || v.IsPercent || d < 0 || d > 170 || d != Math.Floor(d)) throw Fail();
        double r = 1;
        for (int i = 2; i <= (int)d; i++) r *= i;
        return N(r);
    }

    // ---- constantes y funciones ---------------------------------------------------------------------------

    private static bool IsConstant(string s) => s is "pi" or "π" or "e" or "tau" or "τ";

    private static double ConstantValue(string s) => s switch
    {
        "pi" or "π" => Math.PI,
        "e" => Math.E,
        _ => Math.Tau,
    };

    private static bool IsFunction(string s) => s is "sqrt" or "cbrt" or "abs" or "round" or "floor" or "ceil"
        or "ln" or "log" or "log10" or "log2" or "exp" or "sin" or "cos" or "tan" or "asin" or "acos" or "atan"
        or "min" or "max";

    private static double CallFunction(string name, List<double> a)
    {
        if (name is "min" or "max")
        {
            double r = a[0];
            for (int i = 1; i < a.Count; i++) r = name == "min" ? Math.Min(r, a[i]) : Math.Max(r, a[i]);
            return r;
        }
        if (a.Count != 1) throw Fail();
        double x = a[0];
        return name switch
        {
            "sqrt" => Math.Sqrt(x),
            "cbrt" => Math.Cbrt(x),
            "abs" => Math.Abs(x),
            "round" => Math.Round(x, MidpointRounding.AwayFromZero),
            "floor" => Math.Floor(x),
            "ceil" => Math.Ceiling(x),
            "ln" => Math.Log(x),
            "log" or "log10" => Math.Log10(x),
            "log2" => Math.Log2(x),
            "exp" => Math.Exp(x),
            "sin" => Snap(Math.Sin(x)),
            "cos" => Snap(Math.Cos(x)),
            "tan" => Snap(Math.Tan(x)),
            "asin" => Math.Asin(x),
            "acos" => Math.Acos(x),
            "atan" => Math.Atan(x),
            _ => throw Fail(),
        };
    }

    private static double Snap(double d) => Math.Abs(d) < 1e-15 ? 0 : d;
}
