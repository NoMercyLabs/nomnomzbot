// -----------------------------------------------------------------------------
//  Copyright (c) NoMercy Labs.
//
//  This file is part of NomNomzBot. You may use, change and share it for free,
//  for any noncommercial purpose, under the PolyForm Noncommercial License
//  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
//  See LICENSE for details, and TRADEMARKS.md for the name and logo.
//
//  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
// -----------------------------------------------------------------------------

using System.Runtime.CompilerServices;
using Acornima;
using Acornima.Ast;

namespace NomNomzBot.Infrastructure.Commands.Arguments;

/// <summary>
/// Reads which typed words a script uses, from its syntax tree and without running it. It follows
/// <c>bot.args</c> through variables, calls and the script's own functions, so a comment or a message that
/// holds the word "args" never counts. One reader, one script.
/// </summary>
internal sealed class ScriptArgumentReader
{
    // A generated or hostile script must not keep the command list waiting.
    private const int MaximumNodes = 200_000;
    private const int MaximumDepth = 6;

    private static readonly HashSet<string> UserLookups = new(StringComparer.Ordinal)
    {
        "user.get",
        "user.lookup",
        "stats.viewer",
        "tts.voice.get",
        "tts.getVoice",
    };

    private static readonly HashSet<string> NumberReaders = new(StringComparer.Ordinal)
    {
        "Number",
        "parseInt",
        "parseFloat",
        "Number.parseInt",
        "Number.parseFloat",
    };

    private readonly ArgumentReads _reads = new();
    private readonly ScriptValue.WordList _typed = new(1);
    private readonly TemplateArgumentReader _variables = new(
        new Dictionary<string, IReadOnlyList<string>>()
    );
    private readonly ScriptWordMethods _methods;
    private readonly Stack<IFunction> _running = [];
    private ScriptValue? _returned;
    private int _nodes;

    private ScriptArgumentReader()
    {
        _methods = new(_reads, (function, word) => Run(function, [word]));
    }

    public static ArgumentReads Read(string javaScript)
    {
        ScriptArgumentReader reader = new();
        try
        {
            Program program = new Parser().ParseScript(javaScript);
            reader.WalkAll(program.Body, new(null, isFunction: true));
        }
        catch (Exception error)
            when (error is ParseErrorException or InsufficientExecutionStackException)
        {
            // A script that cannot be parsed cannot run either, so it takes nothing.
            return new();
        }

        return reader._reads;
    }

    private void WalkAll(in NodeList<Statement> statements, ScriptScope scope)
    {
        // A function can be called above the line that declares it.
        foreach (Statement statement in statements)
        {
            if (statement is FunctionDeclaration { Id: { } name } function)
                scope.Declare(name.Name, new ScriptValue.Function(function, scope));
        }

        foreach (Statement statement in statements)
            Walk(statement, scope);
    }

    private ScriptValue? Walk(Node? node, ScriptScope scope)
    {
        if (node is null || ++_nodes > MaximumNodes)
            return null;

        RuntimeHelpers.EnsureSufficientExecutionStack();
        switch (node)
        {
            case FunctionDeclaration or ClassDeclaration or ClassExpression:
                return null;
            case BlockStatement block:
                WalkAll(block.Body, new(scope, isFunction: false));
                return null;
            case VariableDeclaration declaration:
                WalkDeclaration(declaration, scope);
                return null;
            case ReturnStatement result:
                ScriptValue? returned = Walk(result.Argument, scope);
                _returned ??= returned;
                return null;
            case ForStatement loop:
                WalkLoop(loop, scope);
                return null;
            case ForOfStatement loop:
                WalkEach(loop, scope);
                return null;
            case ObjectProperty property:
                HandOver([Walk(property.Value, scope)]);
                return null;
            case Expression expression:
                return WalkExpression(expression, scope);
            default:
                foreach (Node? child in node.ChildNodes)
                    Walk(child, scope);
                return null;
        }
    }

    private ScriptValue? WalkExpression(Expression expression, ScriptScope scope)
    {
        switch (expression)
        {
            case Identifier name:
                return Find(name.Name, scope);
            case StringLiteral text:
                return new ScriptValue.Written(text.Value, IsPattern: false);
            case NumericLiteral number:
                return new ScriptValue.Number(number.Value);
            case RegExpLiteral pattern:
                return new ScriptValue.Written(pattern.RegExp.Pattern, IsPattern: true);
            case TemplateLiteral template:
                WalkTemplate(template, scope);
                return null;
            case ParenthesizedExpression wrapped:
                return Walk(wrapped.Expression, scope);
            case ChainExpression chain:
                return Walk(chain.Expression, scope);
            case AwaitExpression awaited:
                return Walk(awaited.Argument, scope);
            case FunctionExpression function:
                return new ScriptValue.Function(function, scope);
            case ArrowFunctionExpression function:
                return new ScriptValue.Function(function, scope);
            case MemberExpression member:
                return WalkMember(member, scope);
            case CallExpression call:
                return WalkCall(call, scope);
            case NewExpression created:
                HandOver(WalkInputs(created.Arguments, scope));
                return null;
            case AssignmentExpression assignment:
                ScriptValue? assigned = Walk(assignment.Right, scope);
                Bind(assignment.Left, assigned, scope, scope.Assign);
                return assigned;
            case BinaryExpression binary:
                return WalkBinary(binary, scope);
            case ConditionalExpression choice:
                Walk(choice.Test, scope);
                return Either(Walk(choice.Consequent, scope), Walk(choice.Alternate, scope));
            case UnaryExpression unary:
                return WalkUnary(unary, scope);
            case ArrayExpression array:
                return WalkArray(array, scope);
            default:
                foreach (Node? child in expression.ChildNodes)
                    HandOver([Walk(child, scope)]);
                return null;
        }
    }

    // "bot" is there from the start; a name the script made itself comes first.
    private static ScriptValue? Find(string name, ScriptScope scope)
    {
        if (scope.TryFind(name, out ScriptValue? value))
            return value;

        return name == "bot" ? new ScriptValue.Bot() : null;
    }

    private void WalkDeclaration(VariableDeclaration declaration, ScriptScope scope)
    {
        Action<string, ScriptValue?> declare = scope.Declare;
        if (declaration.Kind == VariableDeclarationKind.Var)
            declare = scope.DeclareInFunction;

        foreach (VariableDeclarator variable in declaration.Declarations)
            Bind(variable.Id, Walk(variable.Init, scope), scope, declare);
    }

    // Update runs before the body here, so an index that counts up is no plain number when a word is read.
    private void WalkLoop(ForStatement loop, ScriptScope scope)
    {
        ScriptScope inside = new(scope, isFunction: false);
        Walk(loop.Init, inside);
        Walk(loop.Update, inside);
        Walk(loop.Test, inside);
        Walk(loop.Body, inside);
    }

    private void WalkEach(ForOfStatement loop, ScriptScope scope)
    {
        ScriptScope inside = new(scope, isFunction: false);
        ScriptValue? word = null;
        if (Walk(loop.Right, scope) is ScriptValue.WordList list)
            word = _methods.All(list);

        if (loop.Left is VariableDeclaration { Declarations: { Count: > 0 } names })
            Bind(names[0].Id, word, inside, inside.Declare);
        else
            Bind(loop.Left, word, inside, inside.Assign);

        Walk(loop.Body, inside);
    }

    private void Bind(
        Node? target,
        ScriptValue? value,
        ScriptScope scope,
        Action<string, ScriptValue?> store
    )
    {
        switch (target)
        {
            case Identifier name:
                store(name.Name, value);
                break;
            case AssignmentPattern withDefault:
                ScriptValue? fallback = Walk(withDefault.Right, scope);
                Bind(withDefault.Left, value ?? fallback, scope, store);
                break;
            case ObjectPattern pattern:
                foreach (Node property in pattern.Properties)
                    BindProperty(property, value, scope, store);
                break;
            case ArrayPattern pattern:
                BindWords(pattern, value as ScriptValue.WordList, scope, store);
                break;
            case MemberExpression member:
                Walk(member.Object, scope);
                HandOver([value]);
                break;
        }
    }

    // const { args } = bot
    private void BindProperty(
        Node property,
        ScriptValue? source,
        ScriptScope scope,
        Action<string, ScriptValue?> store
    )
    {
        if (property is not Property named)
            return;

        bool isArgs = source is ScriptValue.Bot && named.Key is Identifier { Name: "args" };
        Bind(named.Value, isArgs ? _typed : null, scope, store);
    }

    // const [first, ...rest] = bot.args
    private void BindWords(
        ArrayPattern pattern,
        ScriptValue.WordList? list,
        ScriptScope scope,
        Action<string, ScriptValue?> store
    )
    {
        for (int i = 0; i < pattern.Elements.Count; i++)
        {
            Node? element = pattern.Elements[i];
            if (list is null || element is null)
                Bind(element, null, scope, store);
            else if (element is RestElement rest)
                Bind(rest.Argument, new ScriptValue.WordList(list.From + i), scope, store);
            else
                Bind(element, _methods.WordAt(list, new ScriptValue.Number(i)), scope, store);
        }
    }

    // `@${name}` writes the word as a mention.
    private void WalkTemplate(TemplateLiteral template, ScriptScope scope)
    {
        for (int i = 0; i < template.Expressions.Count; i++)
        {
            ScriptValue? value = Walk(template.Expressions[i], scope);
            HandOver([value]);
            if (template.Quasis[i].Value.Raw.EndsWith('@'))
                NoteUser(value);
        }
    }

    private ScriptValue? WalkMember(MemberExpression member, ScriptScope scope)
    {
        ScriptValue? owner = Walk(member.Object, scope);
        ScriptValue? key = member.Computed ? Walk(member.Property, scope) : null;
        string? name = member switch
        {
            { Computed: false, Property: Identifier plain } => plain.Name,
            _ => (key as ScriptValue.Written)?.Text,
        };
        switch (owner)
        {
            case ScriptValue.Bot when name == "args":
                return _typed;
            case ScriptValue.WordList when name == "length":
                _reads.Count();
                return null;
            case ScriptValue.WordList list when member.Computed:
                return _methods.WordAt(list, key);
            case ScriptValue.Typed typed when key is ScriptValue.Number { Amount: 0 }:
                return new ScriptValue.FirstLetter(typed.Position);
            default:
                return null;
        }
    }

    private ScriptValue? WalkCall(CallExpression call, ScriptScope scope)
    {
        string path = PathOf(call.Callee);
        if (call.Callee is MemberExpression { Computed: false, Property: Identifier method } member)
        {
            ScriptValue? owner = Walk(member.Object, scope);
            List<ScriptValue?> given = WalkInputs(call.Arguments, scope);
            return owner switch
            {
                ScriptValue.Bot => CallBot(method.Name, given),
                null => CallUnknown(path, given),
                _ => _methods.Call(owner, method.Name, given),
            };
        }

        ScriptValue? callee = Walk(call.Callee, scope);
        List<ScriptValue?> inputs = WalkInputs(call.Arguments, scope);
        if (callee is ScriptValue.Function function)
            return Run(function, inputs);

        return CallUnknown(path, inputs);
    }

    private List<ScriptValue?> WalkInputs(in NodeList<Expression> inputs, ScriptScope scope)
    {
        List<ScriptValue?> values = [];
        foreach (Expression input in inputs)
            values.Add(Walk(input, scope));

        return values;
    }

    private ScriptValue? CallBot(string method, List<ScriptValue?> inputs)
    {
        string? key = (inputs.ElementAtOrDefault(0) as ScriptValue.Written)?.Text;
        switch (method)
        {
            case "getVar" when key is not null:
                _variables.ReadVariable(key, ArgumentUse.Text, _reads);
                return null;
            case "call" when key is not null:
                return CallUnknown(key, inputs[1..]);
            default:
                HandOver(inputs);
                return null;
        }
    }

    private ScriptValue? CallUnknown(string path, List<ScriptValue?> inputs)
    {
        ScriptValue? first = inputs.ElementAtOrDefault(0);
        if (path is "Array.from" && first is ScriptValue.WordList list)
            return new ScriptValue.WordList(list.From);

        if (path is "String")
            return first;

        HandOver(inputs);
        if (NumberReaders.Contains(path))
            NoteNumber(first);
        else if (UserLookups.Contains(path.Replace("NomNomz.api.", "")))
            NoteUser(first);

        return null;
    }

    // Code outside the script gets the value: a list is read whole, and a callback may be run.
    private void HandOver(IReadOnlyList<ScriptValue?> values)
    {
        foreach (ScriptValue? value in values)
        {
            if (value is ScriptValue.WordList list)
                _methods.All(list);
            else if (value is ScriptValue.Function function)
                Run(function, []);
        }
    }

    private ScriptValue? Run(ScriptValue.Function function, IReadOnlyList<ScriptValue?> inputs)
    {
        if (_running.Count >= MaximumDepth || _running.Contains(function.Code))
            return null;

        ScriptScope inside = new(function.Scope, isFunction: true);
        for (int i = 0; i < function.Code.Params.Count; i++)
            Bind(function.Code.Params[i], inputs.ElementAtOrDefault(i), inside, inside.Declare);

        ScriptValue? outer = _returned;
        _returned = null;
        _running.Push(function.Code);
        ScriptValue? value = null;
        if (function.Code.Body is BlockStatement body)
            WalkAll(body.Body, inside);
        else
            value = Walk(function.Code.Body, inside);

        _running.Pop();
        value ??= _returned;
        _returned = outer;
        return value;
    }

    private ScriptValue? WalkBinary(BinaryExpression binary, ScriptScope scope)
    {
        ScriptValue? left = Walk(binary.Left, scope);
        ScriptValue? right = Walk(binary.Right, scope);
        switch (binary.Operator)
        {
            case Operator.LogicalOr or Operator.NullishCoalescing:
                return Either(left, right);
            case Operator.LogicalAnd:
                return right;
            case Operator.Equality
            or Operator.StrictEquality
            or Operator.Inequality
            or Operator.StrictInequality:
                NoteFirstLetter(left, right);
                NoteFirstLetter(right, left);
                return null;
            case Operator.Addition
                when left is ScriptValue.Written { IsPattern: false } before
                    && before.Text.EndsWith('@'):
                NoteUser(right);
                return null;
            default:
                HandOver([left, right]);
                return null;
        }
    }

    private ScriptValue? WalkUnary(UnaryExpression unary, ScriptScope scope)
    {
        ScriptValue? value = Walk(unary.Argument, scope);
        if (unary.Operator == Operator.UnaryPlus)
            NoteNumber(value);
        else if (unary is UpdateExpression { Argument: Identifier counter })
            scope.Assign(counter.Name, null);

        return null;
    }

    // [...bot.args] is a copy of the list.
    private ScriptValue? WalkArray(ArrayExpression array, ScriptScope scope)
    {
        if (
            array.Elements is [SpreadElement copied]
            && Walk(copied.Argument, scope) is ScriptValue.WordList list
        )
            return new ScriptValue.WordList(list.From);

        foreach (Expression? element in array.Elements)
            HandOver([Walk(element, scope)]);
        return null;
    }

    // Of two possible values, the one that holds typed words.
    private static ScriptValue? Either(ScriptValue? first, ScriptValue? second) =>
        first switch
        {
            null or ScriptValue.Written or ScriptValue.Number => second ?? first,
            _ => first,
        };

    private void NoteFirstLetter(ScriptValue? letter, ScriptValue? other)
    {
        if (
            letter is ScriptValue.FirstLetter first
            && other is ScriptValue.Written { IsPattern: false, IsMention: true }
        )
            _reads.Word(first.Position, ArgumentUse.User);
    }

    private void NoteUser(ScriptValue? value)
    {
        if (value is ScriptValue.Typed typed)
            _reads.Word(typed.Position, ArgumentUse.User);
    }

    private void NoteNumber(ScriptValue? value)
    {
        if (value is ScriptValue.Typed typed)
            _reads.Word(typed.Position, ArgumentUse.Number);
    }

    // The dotted name of a call, such as "NomNomz.api.user.get"; empty when it is not a plain one.
    private static string PathOf(Expression callee) =>
        callee switch
        {
            Identifier name => name.Name,
            MemberExpression { Computed: false, Property: Identifier last } member =>
                $"{PathOf(member.Object)}.{last.Name}",
            _ => "",
        };
}
