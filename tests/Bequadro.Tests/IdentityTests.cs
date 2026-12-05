using Bequadro.Internal;
using Bequadro.Tests.Interop;
using Bequadro.Tests.Kitchen;
using Bequadro.Tests.Shapes;
using Google.FlatBuffers;

namespace Bequadro.Tests;

/// <summary>
/// SER-003 and SER-011: shared table instances are written once and read back as shared instances, strings in the
/// buffer are read once, and nesting is limited.
/// </summary>
public class IdentityTests
{
    [Fact]
    public void WriteToArray_SharedTables_WritesEachInstanceOnce()
    {
        var shared = new Node { Name = new string('x', 1000) };
        var once = new Graph { Nodes = [shared], Lines = [] };
        var many = new Graph
        {
            Nodes = [shared, shared, shared],
            Lines = [new Line { Start = shared, End = shared }],
            Root = shared,
        };

        var onceSize = Graph.Serializer.WriteToArray(once).Length;
        var bytes = Graph.Serializer.WriteToArray(many);

        // Every reference, from a field, a vector or another table, points at the same position
        var graph = GoogleTable.Root(bytes);
        var line = graph.VectorTable(1, 0);
        int[] positions =
        [
            graph.VectorIndirect(0, 0),
            graph.VectorIndirect(0, 1),
            graph.VectorIndirect(0, 2),
            graph.GetIndirect(2),
            line.GetIndirect(0),
            line.GetIndirect(1),
        ];
        positions.Should().AllBeEquivalentTo(positions[0]);
        graph.VectorTable(0, 0).GetString(0).Should().HaveLength(1000);
        bytes.Length.Should().BeLessThan(onceSize + 100, "the 1000 character node must only be written once");
    }

    /// <summary>
    /// Tables with value equality aren't shared: each reference is written separately, and parses as its own instance.
    /// </summary>
    [Fact]
    public void WriteToArray_SharedValueEqualityTable_WritesEachReference()
    {
        var shared = new Equality.Unit { Symbol = new string('m', 1000) };
        var measure = new Equality.Measure
        {
            Unit = shared,
            Units = [shared, shared, new Equality.Unit { Symbol = shared.Symbol }],
            Item = shared,
        };

        var bytes = Equality.Measure.Serializer.WriteToArray(measure);
        var parsed = Equality.Measure.Serializer.Parse(bytes);

        bytes.Length.Should().BeGreaterThan(5000, "the 1000 character unit must be written for each reference");
        // Equal but separate instances aren't merged either
        Equality.Unit[] units = [parsed.Unit!, parsed.Units![0], parsed.Units[1], parsed.Units[2], parsed.Item.Unit];
        units.Should().AllSatisfy(unit => unit.Should().Be(shared));
        units.Distinct(ReferenceEqualityComparer.Instance).Should().HaveCount(5);
    }

    [Fact]
    public void Parse_ValueEqualityTableReferencedTwice_ReturnsSeparateInstances()
    {
        // The root's next and both of its links point at one table
        var builder = new FlatBufferBuilder(64);
        builder.StartTable(0);
        var leaf = builder.EndTable();
        var links = LinkVector(builder, leaf, 2);
        builder.StartTable(2);
        builder.AddOffset(0, leaf, 0);
        builder.AddOffset(1, links.Value, 0);
        builder.Finish(builder.EndTable());

        var parsed = Equality.Link.Serializer.Parse(builder.SizedByteArray());

        Equality.Link[] all = [parsed.Next!, parsed.Links![0], parsed.Links[1]];
        all.Should().AllSatisfy(link => link.Should().Be(new Equality.Link()));
        all.Distinct(ReferenceEqualityComparer.Instance).Should().HaveCount(3);
    }

    [Fact]
    public void Parse_EveryUOffsetReferencingOneValueEqualityTable_ParsesWithinLimit()
    {
        // 1,000 uoffsets to one table, which parse into 1,001 tables from a buffer of about 4,030 bytes: close to the
        // limit of one per 4 bytes, which only uoffsets read more than once can exceed
        var builder = new FlatBufferBuilder(64);
        builder.StartTable(0);
        var leaf = builder.EndTable();
        var links = LinkVector(builder, leaf, 1000);
        builder.StartTable(2);
        builder.AddOffset(1, links.Value, 0);
        builder.Finish(builder.EndTable());

        var parsed = Equality.Link.Serializer.Parse(builder.SizedByteArray());

        parsed.Links.Should().HaveCount(1000);
    }

    [Fact]
    public void Parse_ValueEqualityTablesReferencedExponentially_ThrowsInvalidData()
    {
        // Each level refers to the level below three times, so the 30 levels would parse into 3^29 tables
        var builder = new FlatBufferBuilder(1024);
        builder.StartTable(0);
        var current = builder.EndTable();
        for (var i = 1; i < 30; i++)
        {
            var links = LinkVector(builder, current, 2);
            builder.StartTable(2);
            builder.AddOffset(0, current, 0);
            builder.AddOffset(1, links.Value, 0);
            current = builder.EndTable();
        }

        builder.Finish(current);
        var bytes = builder.SizedByteArray();

        var parse = () => Equality.Link.Serializer.Parse(bytes);

        parse
            .Should()
            .Throw<InvalidDataException>()
            .WithMessage(
                "The buffer refers to tables with value equality more than once per 4 bytes of buffer, so it would parse into too many tables."
            );
    }

    private static VectorOffset LinkVector(FlatBufferBuilder builder, int offset, int count)
    {
        builder.StartVector(4, count, 4);
        for (var i = 0; i < count; i++)
        {
            builder.AddOffset(offset);
        }

        return builder.EndVector();
    }

    [Fact]
    public void Parse_SharedTables_ReturnsSameInstances()
    {
        var a = new Node { Name = "a" };
        var b = new Node { Name = "b", Neighbors = [a] };
        var graph = new Graph
        {
            Nodes = [a, b],
            Lines = [new Line { Start = a, End = b }, new Line { Start = b, End = a }],
            Root = b,
        };

        var parsed = Graph.Serializer.Parse(Graph.Serializer.WriteToArray(graph));

        var (parsedA, parsedB) = (parsed.Nodes[0], parsed.Nodes[1]);
        parsedA.Should().NotBeSameAs(parsedB);
        parsed.Lines[0].Start.Should().BeSameAs(parsedA);
        parsed.Lines[0].End.Should().BeSameAs(parsedB);
        parsed.Lines[1].Start.Should().BeSameAs(parsedB);
        parsed.Lines[1].End.Should().BeSameAs(parsedA);
        parsed.Root.Should().BeSameAs(parsedB);
        parsedB.Neighbors.Should().ContainSingle().Which.Should().BeSameAs(parsedA);
    }

    [Fact]
    public void Parse_SharedTableInsideUnions_ReturnsSameInstance()
    {
        var circle = new Circle { Center = TestData.Vec(1, 2, 3) };
        var sink = TestData.MinimalSink();
        sink.Shape = circle;
        sink.RequiredShape = circle;
        sink.Shapes = [circle, circle];

        var parsed = Sink.Serializer.Parse(Sink.Serializer.WriteToArray(sink));

        parsed.Shape.Circle.Should().BeSameAs(parsed.RequiredShape.Circle);
        parsed.Shapes!.Select(s => s.Circle).Should().AllSatisfy(c => c.Should().BeSameAs(parsed.RequiredShape.Circle));
    }

    [Fact]
    public void Parse_RootReferencedByChild_ReturnsRootInstance()
    {
        var sink = TestData.MinimalSink();
        var child = TestData.MinimalSink();
        sink.Children = [child];
        sink.Child = child;

        var parsed = Sink.Serializer.Parse(Sink.Serializer.WriteToArray(sink));

        parsed.Child.Should().BeSameAs(parsed.Children![0]);
    }

    [Fact]
    public void Parse_TwoBuffers_DoesNotShareInstances()
    {
        var bytes = Graph.Serializer.WriteToArray(new Graph { Nodes = [new Node { Name = "n" }], Lines = [] });

        var first = Graph.Serializer.Parse(bytes, shareStrings: true);
        var second = Graph.Serializer.Parse(bytes, shareStrings: true);

        first.Nodes[0].Should().NotBeSameAs(second.Nodes[0]);
        first.Nodes[0].Name.Should().NotBeSameAs(second.Nodes[0].Name);
    }

    [Fact]
    public void Parse_SharedStringsWithShareStrings_ReturnsSameInstances()
    {
        var builder = new FlatBufferBuilder(1024);
        var first = builder.CreateSharedString("first");
        var second = builder.CreateSharedString("second");
        var bytes = BuildGraph(builder, [first, second, first, second, first]);

        var nodes = Graph.Serializer.Parse(bytes, shareStrings: true).Nodes;

        nodes.Select(n => n.Name).Should().Equal("first", "second", "first", "second", "first");
        nodes[0].Name.Should().NotBeSameAs(nodes[1].Name);
        nodes[2].Name.Should().BeSameAs(nodes[0].Name).And.BeSameAs(nodes[4].Name);
        nodes[3].Name.Should().BeSameAs(nodes[1].Name);
    }

    [Fact]
    public void Parse_SharedStringsByDefault_ReturnsSeparateCopies()
    {
        var builder = new FlatBufferBuilder(1024);
        var shared = builder.CreateSharedString("shared");
        var bytes = BuildGraph(builder, [shared, shared]);

        var nodes = Graph.Serializer.Parse(bytes).Nodes;

        nodes[0].Name.Should().Be("shared").And.NotBeSameAs(nodes[1].Name);
        nodes[1].Name.Should().Be("shared");
    }

    [Fact]
    public void WriteToArray_ShareStrings_WritesEqualStringsOnce()
    {
        var sink = TestData.MinimalSink();
        sink.Name = new string('x', 1000);
        sink.Title = new string('x', 1000);
        sink.Strings = [new string('x', 1000), "other", new string('x', 1000)];

        var shared = Sink.Serializer.WriteToArray(sink, shareStrings: true);
        var separate = Sink.Serializer.WriteToArray(sink);

        separate.Length.Should().BeGreaterThan(shared.Length + 3000, "by default each of the four has its own copy");
        var google = GoogleTable.Root(shared);
        google.GetString(0).Should().Be(sink.Name, "the official reader follows shared strings");
        google.GetString(1).Should().Be(sink.Name);
        var parsed = Sink.Serializer.Parse(shared, shareStrings: true);
        parsed.Name.Should().Be(sink.Name);
        parsed.Title.Should().BeSameAs(parsed.Name);
        parsed.Strings.Should().Equal(sink.Name, "other", sink.Name);
        parsed.Strings![0].Should().BeSameAs(parsed.Name);
        parsed.Strings[2].Should().BeSameAs(parsed.Name);
    }

    [Fact]
    public void Parse_LongStringReferencedManyTimesWithShareStrings_DecodesItOnce()
    {
        var builder = new FlatBufferBuilder(1024);
        var shared = builder.CreateSharedString(new string('x', 100_000));
        var bytes = BuildGraph(builder, Enumerable.Repeat(shared, 1000).ToArray());
        Graph.Serializer.Parse(bytes, shareStrings: true);

        var before = GC.GetAllocatedBytesForCurrentThread();
        var nodes = Graph.Serializer.Parse(bytes, shareStrings: true).Nodes;
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        nodes.Should().AllSatisfy(n => n.Name.Should().BeSameAs(nodes[0].Name));
        allocated
            .Should()
            .BeLessThan(1024 * 1024, "one copy of the string is 200 KB, but one per node would be 200 MB");
    }

    [Fact]
    public void StringLookup_UnalignedPositionsSharingAMark_KeepTheirOwnStrings()
    {
        var lookup = new StringLookup();
        lookup.Start(64);

        lookup.TryGet(8, out _).Should().BeFalse();
        lookup.Add(8, "aligned");
        lookup.TryGet(9, out _).Should().BeFalse("position 9 shares a mark with 8, but was never read");
        lookup.Add(9, "unaligned");

        lookup.TryGet(8, out var aligned).Should().BeTrue();
        aligned.Should().Be("aligned");
        lookup.TryGet(9, out var unaligned).Should().BeTrue();
        unaligned.Should().Be("unaligned");

        lookup.Reset();
        lookup.Start(64);
        lookup.TryGet(8, out _).Should().BeFalse("a reset lookup holds nothing from the previous parse");
    }

    [Fact]
    public void WriteToArray_TablesNestedToParseLimit_RoundTrips()
    {
        var parsed = Node.Serializer.Parse(Node.Serializer.WriteToArray(Chain(64)));

        var depth = 1;
        for (var node = parsed; node.Self is { } next; node = next)
        {
            depth++;
        }

        depth.Should().Be(64);
    }

    [Theory]
    [InlineData(65)]
    [InlineData(100_000)]
    public void WriteToArray_TablesNestedBeyondParseLimit_ThrowsInvalidOperation(int length)
    {
        var write = () => Node.Serializer.WriteToArray(Chain(length));

        write.Should().Throw<InvalidOperationException>().WithMessage("*more than 64 levels*Node' is at level 65.");
        Node.Serializer.WriteToArray(Chain(64)).Should().NotBeEmpty("a failed write leaves the writer reusable");
    }

    [Fact]
    public void WriteToArray_ParsedGraph_PreservesSharing()
    {
        var node = new Node { Name = "n" };
        var graph = new Graph { Nodes = [node], Lines = [new Line { Start = node, End = node }] };
        var parsed = Graph.Serializer.Parse(Graph.Serializer.WriteToArray(graph));

        var reparsed = Graph.Serializer.Parse(Graph.Serializer.WriteToArray(parsed));

        reparsed.Lines[0].Start.Should().BeSameAs(reparsed.Nodes[0]).And.BeSameAs(reparsed.Lines[0].End);
    }

    [Fact]
    public void WriteToArray_DirectCycle_ThrowsInvalidOperation()
    {
        var node = new Node();
        node.Self = node;

        var write = () => Graph.Serializer.WriteToArray(new Graph { Nodes = [node], Lines = [] });

        write.Should().Throw<InvalidOperationException>().WithMessage("*cycle*Node*");
    }

    [Fact]
    public void WriteToArray_IndirectCycle_ThrowsInvalidOperation()
    {
        var a = new Node();
        var b = new Node { Neighbors = [a] };
        a.Neighbors = [b];

        var write = () => Graph.Serializer.WriteToArray(new Graph { Nodes = [a], Lines = [] });

        write.Should().Throw<InvalidOperationException>().WithMessage("*cycle*");
    }

    [Fact]
    public void WriteToArray_CycleOfValueEqualityTables_ThrowsNestingLimit()
    {
        // Not in the identity map, so the cycle is written again at every level until the nesting limit
        var link = new Equality.Link();
        link.Links = [link];

        var write = () => Equality.Link.Serializer.WriteToArray(link);

        write
            .Should()
            .Throw<InvalidOperationException>()
            .WithMessage(
                "*more than 64 levels deep*'Bequadro.Tests.Equality.Link' is at level 65. Tables with value equality are written for every reference, so a reference cycle of them also nests this deep."
            );
    }

    [Fact]
    public void WriteToArray_ValueEqualityTableWrittenAgainBeyondLimit_ThrowsInvalidOperation()
    {
        // The root's first link holds a table at level 3. Its second link is a chain that reaches the same link at
        // level 64, where it is written again, so its table is at level 65
        var shared = new Equality.Link { Next = new Equality.Link() };
        var chain = shared;
        for (var i = 0; i < 62; i++)
        {
            chain = new Equality.Link { Next = chain };
        }

        var write = () => Equality.Link.Serializer.WriteToArray(new Equality.Link { Links = [shared, chain] });

        write
            .Should()
            .Throw<InvalidOperationException>()
            .WithMessage("*more than 64 levels deep*'Bequadro.Tests.Equality.Link' is at level 65.*");
    }

    [Fact]
    public void Parse_ValueEqualityTableReadAgainBeyondLimit_ThrowsInvalidData()
    {
        // The same shape as a buffer: the root's links point at one table directly and through a chain, which reaches
        // it at level 64, where it is read again, so its table is at level 65
        var builder = new FlatBufferBuilder(1024);
        builder.StartTable(0);
        var leaf = builder.EndTable();
        builder.StartTable(1);
        builder.AddOffset(0, leaf, 0);
        var shared = builder.EndTable();
        var chain = shared;
        for (var i = 0; i < 62; i++)
        {
            builder.StartTable(1);
            builder.AddOffset(0, chain, 0);
            chain = builder.EndTable();
        }

        builder.StartVector(4, 2, 4);
        builder.AddOffset(chain);
        builder.AddOffset(shared);
        var links = builder.EndVector();
        builder.StartTable(2);
        builder.AddOffset(1, links.Value, 0);
        builder.Finish(builder.EndTable());
        var bytes = builder.SizedByteArray();

        var parse = () => Equality.Link.Serializer.Parse(bytes);

        parse
            .Should()
            .Throw<InvalidDataException>()
            .WithMessage("The buffer exceeds the maximum table nesting depth of 64.");
    }

    [Fact]
    public void WriteToArray_CycleThroughValueEqualityTableAndAnother_ThrowsCycle()
    {
        // The anchor is in the identity map, so the cycle is found when the write reaches it again
        var link = new Equality.Link();
        link.Anchor = new Equality.Anchor { Link = link };

        var write = () => Equality.Link.Serializer.WriteToArray(link);

        write
            .Should()
            .Throw<InvalidOperationException>()
            .WithMessage(
                "Cannot serialize a reference cycle: an instance of 'Bequadro.Tests.Equality.Anchor' contains itself."
            );
    }

    [Fact]
    public void WriteToArray_AfterFailedWrite_SucceedsOnSameThread()
    {
        var node = new Node();
        node.Self = node;
        var failing = () => Graph.Serializer.WriteToArray(new Graph { Nodes = [node], Lines = [] });
        failing.Should().Throw<InvalidOperationException>();

        var bytes = Graph.Serializer.WriteToArray(new Graph { Nodes = [new Node { Name = "ok" }], Lines = [] });

        Graph.Serializer.Parse(bytes).Nodes[0].Name.Should().Be("ok");
    }

    private static Node Chain(int length)
    {
        var node = new Node();
        for (var i = 1; i < length; i++)
        {
            node = new Node { Self = node };
        }

        return node;
    }

    /// <summary>
    /// Builds a Graph with the official builder, with one node per name, so names can share a string.
    /// </summary>
    private static byte[] BuildGraph(FlatBufferBuilder builder, StringOffset[] names)
    {
        var nodes = new int[names.Length];
        for (var i = 0; i < names.Length; i++)
        {
            builder.StartTable(3);
            builder.AddOffset(0, names[i].Value, 0);
            nodes[i] = builder.EndTable();
        }

        var nodesVector = CreateOffsetVector(builder, nodes);
        var linesVector = CreateOffsetVector(builder, []);
        builder.StartTable(3);
        builder.AddOffset(0, nodesVector, 0);
        builder.AddOffset(1, linesVector, 0);
        builder.Finish(builder.EndTable());
        return builder.SizedByteArray();
    }

    private static int CreateOffsetVector(FlatBufferBuilder builder, int[] offsets)
    {
        builder.StartVector(4, offsets.Length, 4);
        for (var i = offsets.Length - 1; i >= 0; i--)
        {
            builder.AddOffset(offsets[i]);
        }

        return builder.EndVector().Value;
    }
}
