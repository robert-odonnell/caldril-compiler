using Caldril.Diagnostics;

namespace Caldril.TypeScript.Frontend.Tests;

// CMP-HIL-006(12). Distinguish a read-only consumer from an unsafe store.
public sealed class ProfileRelationTests
{
    private const string Animals = """
        class Animal { name: string = "animal"; }
        class Dog extends Animal { bark(): string { return "woof"; } }

        """;

    [Theory]
    [InlineData("const dogs: Dog[] = [new Dog()];\nconst animals: Animal[] = dogs; animals.push(new Animal());",
        "dogs", "Writing or deleting a field through an incompatible type", "The source type is 'Dog[]' and the destination is 'Animal[]'. Write through the original type or make a separate copy.")]
    [InlineData("const pair: [Dog, Dog] = [new Dog(), new Dog()];\nconst view: [Animal, Animal] = pair; view[0] = new Animal();",
        "pair", "Writing or deleting a field through an incompatible type", "The source type is '[Dog, Dog]' and the destination is '[Animal, Animal]'. Write through the original type or make a separate copy.")]
    [InlineData("interface Handler { handle(a: Animal): string; }\nclass DogHandler implements Handler { handle(d: Dog): string { return d.bark(); } } const h: Handler = new DogHandler(); h.handle(new Animal());",
        "new DogHandler()", "Passing an argument outside the method's declared parameter type", "The source type is 'DogHandler' and the destination is 'Handler' at 'handle'. Accept every argument allowed by the exposed signature.")]
    [InlineData("interface AnimalSink { put(a: Animal): void; }\ninterface DogSink { put(d: Dog): void; }\nfunction use(s: DogSink): AnimalSink { return s; }",
        "s", "Assigning a method that accepts fewer values than callers may pass", "The source type is 'DogSink' and the destination is 'AnimalSink' at 'put'. Match the method parameter types at the declaration.")]
    public async Task RefusesWhatOnlyTypeScriptAccepts(string program, string at, string relation, string rule)
    {
        var source = Animals + program;
        var compilation = await Toolchain.CompileAsync(source);
        Assert.Null(compilation.Image);
        var refusal = Assert.Single(compilation.Diagnostics.Items);
        Assert.Equal(DiagnosticCode.TypeCheckError, refusal.Code);
        Assert.Equal($"{relation} is not in Caldril at level 4. {rule}", refusal.Message);
        Assert.Equal(at, source.Substring(refusal.Span.Start, refusal.Span.Length));
    }

    [Fact]
    public async Task AcceptsAFreshArrayLiteral()
    {
        var compilation = await Toolchain.CompileAsync(Animals + "const animals: Animal[] = [new Dog(), new Dog()];\nconst pair: [Animal, Animal] = [new Dog(), new Dog()];");
        Assert.True(compilation.Succeeded, TypeScriptProjects.Describe(compilation));
    }

    // Both accept: a class instance as its base at an initializer, an argument, a return, an
    // assignment and a property assignment, and an override with its base's parameter types.
    //
    [Fact]
    public async Task RunsWhatBothAccept()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            class Food { label(): string { return "food"; } }
            class Bone extends Food { override label(): string { return "bone"; } }
            class Animal {
              name: string;
              constructor(name: string) { this.name = name; }
              eat(food: Food): string { return this.name + " eats " + food.label(); }
            }
            class Dog extends Animal {
              override eat(food: Food): string { return this.name + " chews " + food.label(); }
            }
            class Keeper {
              favourite: Animal = new Animal("cat");
              feed(animal: Animal, food: Food): string { return animal.eat(food); }
            }
            function adopt(): Animal { return new Dog("rex"); }
            const keeper = new Keeper();
            let pet: Animal = adopt();
            console.log(keeper.feed(pet, new Bone()));
            pet = new Animal("tom");
            console.log(keeper.feed(pet, new Food()));
            keeper.favourite = new Dog("fido");
            console.log(keeper.favourite.eat(new Bone()));
            const feedAll = (first: Animal, second: Animal): string => first.eat(new Food()) + ", " + second.eat(new Bone());
            console.log(feedAll(new Dog("max"), pet));
            """);
        Assert.True(run.ExitCode == 0, $"exit {run.ExitCode}: {run.StandardError}");
        Assert.Equal("rex chews bone\ntom eats food\nfido chews bone\nmax chews food, tom eats bone\n", run.StandardOutput.Replace("\r\n", "\n", StringComparison.Ordinal));
    }

    // A generic method whose result captures its own type parameter (upstream 7fd47c1447, #65777,
    // from genericSignatureTypeParameterCapture.ts). The checker must distinguish the two results.
    [Fact]
    public async Task TheCheckerRefusesAGenericMethodWhoseResultCapturesItsTypeParameter()
    {
        const string source = """
            interface X<T> { h<M>(a: M, b: T): [X<M>, T]; }
            interface Y<T> { h<M>(a: M, b: T): [Y<M>, M | string]; }
            function widen(x: X<string>): Y<string> { return x; }
            """;
        var compilation = await Toolchain.CompileAsync(source);
        Assert.Null(compilation.Image);
        var refusal = Assert.Single(compilation.Diagnostics.Items, static d => d.Code == DiagnosticCode.TypeCheckError);
        Assert.True(refusal.Matches("TS2322: Type 'X<string>' is not assignable to type 'Y<string>'."), refusal.ToString());
        Assert.StartsWith("return x;", source[refusal.Span.Start..], StringComparison.Ordinal);
        Assert.DoesNotContain(compilation.Diagnostics.Items, static d => d.Rule == "profile-assignability");
    }
}
