using EstrichOne.Api.Modules.Planning;
using Shouldly;

namespace EstrichOne.Api.Tests.Documentation;

/// <summary>Kurzform der Namen in Plänen: gleiche Regel wie im Web und in den Apps.</summary>
public class PersonNameTests
{
    [Theory]
    [InlineData("Florian Scheibel", "F. Scheibel")]
    [InlineData("  Florian   Scheibel ", "F. Scheibel")]
    [InlineData("Karl-Heinz Müller", "K.-H. Müller")]
    [InlineData("Anna Maria Huber-Lang", "A. Huber-Lang")]
    [InlineData("Anna von der Heide", "A. von der Heide")]
    [InlineData("Dr. Eva Berg", "E. Berg")]
    [InlineData("Scheibel, Florian", "F. Scheibel")]
    [InlineData("Max Huber (Leitung)", "M. Huber (Leitung)")]
    [InlineData("F. Scheibel", "F. Scheibel")]
    [InlineData("Lager", "Lager")]
    [InlineData("", "")]
    public void Kurzform(string name, string expected) => PersonName.Short(name).Replace('\u00A0', ' ').ShouldBe(expected);

    [Fact]
    public void Gleiche_Kurzformen_stehen_ausgeschrieben()
    {
        var brief = PersonName.Shortener(["Max Huber", "Maria Huber", "Lukas Brandl", "Lukas Brandl"]);
        brief("Max Huber").ShouldBe("Max Huber");
        brief("Maria Huber").ShouldBe("Maria Huber");
        brief("Lukas Brandl").ShouldBe("L.\u00A0Brandl");
    }
}
