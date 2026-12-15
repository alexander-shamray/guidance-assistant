using GuidanceAssistant.Evals.Recording;
using GuidanceAssistant.UnitTests.Answering;
using Microsoft.Extensions.AI;

namespace GuidanceAssistant.UnitTests.Evals;

public sealed class RecordingTests : IDisposable
{
    private readonly TemporaryDirectory _directory = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _directory.Dispose();

    private RecordingStore Store(bool forget = false) => new(_directory.Path, forget);

    private RecordingChatClient Chat(
        IChatClient? inner,
        RecordingMode mode,
        RecordingStore? store = null,
        string kind = "chat") => new(inner, kind, "a-model", store ?? Store(), mode);

    private static RecordingEmbeddingGenerator Embeddings(
        CountingGenerator? inner,
        RecordingMode mode,
        RecordingStore store) => new(inner, "an-embedding-model", store, mode);

    private static string Key(
        string kind = "chat",
        string model = "a-model",
        ChatMessage[]? messages = null,
        Action<ChatOptions>? change = null)
    {
        ChatOptions options = new()
        {
            Temperature = 0,
            MaxOutputTokens = 1200,
            ResponseFormat = ChatResponseFormat.ForJsonSchema<int>(),
            Tools = [AIFunctionFactory.Create(() => 1, "first_tool")],
        };
        change?.Invoke(options);

        return RequestKey.ForChat(
            kind,
            model,
            messages ?? [new ChatMessage(ChatRole.System, "Rules."), new ChatMessage(ChatRole.User, "When?")],
            options);
    }

    public static TheoryData<string, string> Changes => new()
    {
        { "kind", Key(kind: "judge") },
        { "model", Key(model: "another-model") },
        { "text", Key(messages: [new(ChatRole.System, "Rules!"), new(ChatRole.User, "When?")]) },
        { "role", Key(messages: [new(ChatRole.User, "Rules."), new(ChatRole.User, "When?")]) },
        { "split", Key(messages: [new(ChatRole.System, "Rules.When?")]) },
        { "schema", Key(change: options => options.ResponseFormat = ChatResponseFormat.ForJsonSchema<string>()) },
        { "no schema", Key(change: options => options.ResponseFormat = null) },
        { "temperature", Key(change: options => options.Temperature = 0.1f) },
        { "limit", Key(change: options => options.MaxOutputTokens = 1201) },
        { "another setting", Key(change: options => options.TopP = 0.5f) },
        { "no tools", Key(change: options => options.Tools = []) },
        { "tool's name", Key(change: options => options.Tools = [AIFunctionFactory.Create(() => 1, "second_tool")]) },
        {
            "tool's description",
            Key(change: options => options.Tools = [AIFunctionFactory.Create(() => 1, "first_tool", "Says one.")])
        },
        {
            "tool's parameters",
            Key(change: options => options.Tools = [AIFunctionFactory.Create((int year) => year, "first_tool")])
        },
    };

    [Theory]
    [MemberData(nameof(Changes))]
    public void The_key_changes_with_every_part_of_the_request(string part, string key) =>
        key.ShouldNotBe(Key(), part);

    [Fact]
    public void The_same_request_has_the_same_key_on_every_system()
    {
        ChatMessage[] windows = [new(ChatRole.User, "One.\r\nTwo.")];
        ChatMessage[] linux = [new(ChatRole.User, "One.\nTwo.")];

        Key().ShouldMatch("^[0-9a-f]{64}$");
        Key().ShouldBe(Key());
        Key(messages: windows).ShouldBe(Key(messages: linux));
    }

    [Fact]
    public void The_key_of_an_embedding_changes_with_the_model_and_the_text()
    {
        string key = RequestKey.ForEmbedding("a", "bc");

        RequestKey.ForEmbedding("a", "bc").ShouldBe(key);
        RequestKey.ForEmbedding("ab", "c").ShouldNotBe(key);
        RequestKey.ForEmbedding("a", "bd").ShouldNotBe(key);
    }

    [Fact]
    public async Task Replay_without_a_recording_throws_and_names_the_command()
    {
        RecordingMissingException missing = await Should.ThrowAsync<RecordingMissingException>(
            () => Chat(inner: null, RecordingMode.Replay).GetResponseAsync("When?", cancellationToken: Ct));

        missing.Message.ShouldContain("dotnet run --project evals/GuidanceAssistant.Evals -- record");
        await Should.ThrowAsync<RecordingMissingException>(
            () => Embeddings(null, RecordingMode.Replay, Store()).GenerateAsync(["a"], cancellationToken: Ct));
    }

    [Fact]
    public async Task Replay_never_calls_the_inner_client()
    {
        using ScriptedChatClient model = new("First.", "Second.");
        await Chat(model, RecordingMode.Record).GetResponseAsync("When?", cancellationToken: Ct);
        RecordingChatClient replay = Chat(model, RecordingMode.Replay);

        await replay.GetResponseAsync("When?", cancellationToken: Ct);
        await Should.ThrowAsync<RecordingMissingException>(
            () => replay.GetResponseAsync("How?", cancellationToken: Ct));

        model.Requests.Count.ShouldBe(1);
    }

    [Theory]
    [InlineData("At £90,000.", "stop")]
    [InlineData("At £90,0[cut]", "length")]
    public async Task Record_calls_once_and_replay_returns_the_same_reply(string scripted, string reason)
    {
        using ScriptedChatClient model = new(scripted);
        RecordingChatClient record = Chat(model, RecordingMode.Record);
        ChatResponse first = await record.GetResponseAsync("When?", cancellationToken: Ct);
        await record.GetResponseAsync("When?", cancellationToken: Ct);

        ChatResponse replayed =
            await Chat(inner: null, RecordingMode.Replay).GetResponseAsync("When?", cancellationToken: Ct);

        model.Requests.Count.ShouldBe(1);
        replayed.Text.ShouldBe(first.Text);
        replayed.ModelId.ShouldBe("scripted-model");
        record.Models.ShouldBe(["scripted-model"]);
        replayed.FinishReason.ShouldBe(new ChatFinishReason(reason));
        replayed.Usage.ShouldNotBeNull().InputTokenCount.ShouldBe(100);
        replayed.Usage.OutputTokenCount.ShouldBe(10);
        replayed.Usage.TotalTokenCount.ShouldBe(110);
    }

    [Fact]
    public async Task Replay_gives_the_time_the_model_took_and_not_its_own()
    {
        RecordingStore store = Store();
        ChatMessage[] request = [new(ChatRole.User, "When?")];
        string key = RequestKey.ForChat("chat", "a-model", request, options: null);
        store.Add(
            "chat", "a-case", new ChatRecording(key, "Now.", "a-model", "stop", 1, 1, 2, ElapsedMilliseconds: 1500));
        RecordingChatClient replay = Chat(inner: null, RecordingMode.Replay, store);

        await replay.GetResponseAsync(request, cancellationToken: Ct);
        await replay.GetResponseAsync(request, cancellationToken: Ct);

        replay.ModelTime.ShouldBe(TimeSpan.FromSeconds(3));
    }

    [Fact]
    public async Task Recording_all_asks_again_and_keeps_the_new_reply()
    {
        using ScriptedChatClient model = new("Old.", "New.");
        await Chat(model, RecordingMode.Record).GetResponseAsync("When?", cancellationToken: Ct);

        RecordingChatClient again = Chat(model, RecordingMode.Record, Store(forget: true));
        await again.GetResponseAsync("When?", cancellationToken: Ct);
        (await again.GetResponseAsync("When?", cancellationToken: Ct))
            .Text.ShouldBe("New.", "Once in a run is enough.");

        (await Chat(inner: null, RecordingMode.Replay).GetResponseAsync("When?", cancellationToken: Ct))
            .Text.ShouldBe("New.");
    }

    [Fact]
    public async Task Vectors_are_recorded_again_too_and_once_for_each_text()
    {
        using CountingGenerator model = new();
        RecordingStore old = Store();
        await Embeddings(model, RecordingMode.Record, old).GenerateAsync(["a"], cancellationToken: Ct);
        old.Save();

        RecordingEmbeddingGenerator again = Embeddings(model, RecordingMode.Record, Store(forget: true));
        await again.GenerateAsync(["a"], cancellationToken: Ct);
        await again.GenerateAsync(["a"], cancellationToken: Ct);

        model.Texts.ShouldBe(["a", "a"]);
    }

    [Fact]
    public async Task A_run_that_stopped_has_kept_its_replies_and_its_vectors()
    {
        using ScriptedChatClient model = new("Now.");
        using CountingGenerator embedder = new();
        RecordingStore stopped = Store();
        await Chat(model, RecordingMode.Record, stopped).GetResponseAsync("When?", cancellationToken: Ct);
        await Embeddings(embedder, RecordingMode.Record, stopped).GenerateAsync(["a"], cancellationToken: Ct);

        await Chat(inner: null, RecordingMode.Replay).GetResponseAsync("When?", cancellationToken: Ct);
        await Embeddings(null, RecordingMode.Replay, Store()).GenerateAsync(["a"], cancellationToken: Ct);
    }

    [Fact]
    public async Task A_line_that_was_half_written_is_dropped_and_the_next_vector_is_whole()
    {
        using CountingGenerator model = new();
        await Embeddings(model, RecordingMode.Record, Store()).GenerateAsync(["a"], cancellationToken: Ct);
        string file = Path.Combine(_directory.Path, "embeddings.jsonl");
        File.AppendAllText(file, "{\"request\":\"12");
        string cut = File.ReadAllText(file);
        await Embeddings(null, RecordingMode.Replay, Store()).GenerateAsync(["a"], cancellationToken: Ct);
        File.ReadAllText(file).ShouldBe(cut, "Replay writes nothing.");

        await Embeddings(model, RecordingMode.Record, Store()).GenerateAsync(["a", "bb"], cancellationToken: Ct);
        await Embeddings(null, RecordingMode.Replay, Store()).GenerateAsync(["a", "bb"], cancellationToken: Ct);

        model.Texts.ShouldBe(["a", "bb"]);
    }

    [Fact]
    public async Task Two_replies_to_one_request_are_refused()
    {
        using ScriptedChatClient model = new("Now.");
        await Chat(model, RecordingMode.Record).GetResponseAsync("When?", cancellationToken: Ct);
        string file = Directory.EnumerateFiles(Path.Combine(_directory.Path, "chat")).Single();
        File.Copy(file, Path.Combine(_directory.Path, "chat", "renamed.json"));

        (await Should.ThrowAsync<InvalidDataException>(
            () => Chat(null, RecordingMode.Replay).GetResponseAsync("When?", cancellationToken: Ct)))
            .Message.ShouldContain("renamed.json");
    }

    [Fact]
    public async Task A_reply_is_in_a_file_named_after_its_case_and_a_changed_request_takes_its_place()
    {
        using ScriptedChatClient model = new("Old.", "Repaired.", "New.", "Repaired again.");
        await RunAsync("When?", "Again.");
        await RunAsync("When exactly?", "Once more.");

        Directory.EnumerateFiles(Path.Combine(_directory.Path, "chat")).Select(Path.GetFileName).Order()
            .ShouldBe(["vat-2.json", "vat.json"]);
        File.ReadAllText(Path.Combine(_directory.Path, "chat", "vat.json")).ShouldContain("New.");
        File.ReadAllText(Path.Combine(_directory.Path, "chat", "vat-2.json")).ShouldContain("Repaired again.");

        async Task RunAsync(params string[] questions)
        {
            RecordingStore store = Store();
            RecordingChatClient chat = Chat(model, RecordingMode.Record, store);
            chat.Subject = "vat";
            foreach (string question in questions)
                await chat.GetResponseAsync(question, cancellationToken: Ct);
            store.Save();
        }
    }

    [Fact]
    public async Task What_a_recording_cannot_hold_is_refused()
    {
        using ScriptedChatClient model = new("Now.");
        ChatOptions raw = new() { RawRepresentationFactory = _ => new object() };
        using CallingClient calling = new();

        await Should.ThrowAsync<NotSupportedException>(
            () => Chat(model, RecordingMode.Record).GetResponseAsync("When?", raw, Ct));
        await Should.ThrowAsync<NotSupportedException>(
            () => Chat(calling, RecordingMode.Record).GetResponseAsync("When?", cancellationToken: Ct));
    }

    [Fact]
    public async Task No_vector_is_taken_for_a_secret()
    {
        using CountingGenerator model = new();
        await Embeddings(model, RecordingMode.Record, Store()).GenerateAsync(["a"], cancellationToken: Ct);

        File.ReadAllText(Path.Combine(_directory.Path, "embeddings.jsonl")).ShouldNotContain("\"key\"");
    }

    [Fact]
    public async Task Only_texts_without_a_recording_are_embedded_and_every_vector_is_replayed_exactly()
    {
        using CountingGenerator model = new();
        RecordingStore first = Store();
        await Embeddings(model, RecordingMode.Record, first).GenerateAsync(["a", "bb"], cancellationToken: Ct);
        first.Save();
        RecordingStore second = Store();

        GeneratedEmbeddings<Embedding<float>> vectors = await Embeddings(model, RecordingMode.Record, second)
            .GenerateAsync(["bb", "ccc", "a"], cancellationToken: Ct);
        second.Save();

        model.Texts.ShouldBe(["a", "bb", "ccc"]);
        vectors.Select(vector => vector.Vector.ToArray())
            .ShouldBe([CountingGenerator.Of("bb"), CountingGenerator.Of("ccc"), CountingGenerator.Of("a")]);
        (await Embeddings(null, RecordingMode.Replay, Store()).GenerateAsync(["ccc"], cancellationToken: Ct))
            .Single().Vector.ToArray().ShouldBe(CountingGenerator.Of("ccc"));
    }

    [Fact]
    public async Task Saving_removes_recordings_the_run_did_not_use()
    {
        using ScriptedChatClient model = new("First.", "Second.", "Judged.");
        using CountingGenerator embedder = new();
        RecordingStore old = Store();
        await Chat(model, RecordingMode.Record, old).GetResponseAsync("When?", cancellationToken: Ct);
        await Chat(model, RecordingMode.Record, old).GetResponseAsync("How?", cancellationToken: Ct);
        await Chat(model, RecordingMode.Record, old, "judge").GetResponseAsync("When?", cancellationToken: Ct);
        await Embeddings(embedder, RecordingMode.Record, old).GenerateAsync(["a", "bb"], cancellationToken: Ct);
        old.Save();
        Files().Count.ShouldBe(4);

        RecordingStore current = Store();
        await Chat(model, RecordingMode.Record, current).GetResponseAsync("How?", cancellationToken: Ct);
        await Embeddings(embedder, RecordingMode.Record, current).GenerateAsync(["bb"], cancellationToken: Ct);
        Files().Count.ShouldBe(4, "Nothing is removed before the run is complete.");
        current.Save();

        Files().Count.ShouldBe(2);
        File.ReadAllLines(Path.Combine(_directory.Path, "embeddings.jsonl")).Length.ShouldBe(1);
        model.Requests.Count.ShouldBe(3);

        List<string> Files() => [.. Directory.EnumerateFiles(_directory.Path, "*", SearchOption.AllDirectories)];
    }

    [Fact]
    public async Task Recordings_have_the_same_bytes_on_every_system()
    {
        using ScriptedChatClient model = new("One.\nTwo £.");
        using CountingGenerator embedder = new();
        RecordingStore store = Store();
        await Chat(model, RecordingMode.Record, store).GetResponseAsync("When?", cancellationToken: Ct);
        await Embeddings(embedder, RecordingMode.Record, store)
            .GenerateAsync(["bb", "a", "ccc"], cancellationToken: Ct);
        store.Save();

        string[] lines = File.ReadAllLines(Path.Combine(_directory.Path, "embeddings.jsonl"));
        lines.ShouldBe(lines.Order(StringComparer.Ordinal));
        foreach (string file in Directory.EnumerateFiles(_directory.Path, "*", SearchOption.AllDirectories))
        {
            string text = File.ReadAllText(file);
            text.ShouldNotContain("\r");
            text.ShouldEndWith("\n");
        }

        File.ReadAllText(Directory.EnumerateFiles(Path.Combine(_directory.Path, "chat")).Single()).ShouldContain("£");
    }

    /// <summary>A model that replies with a call of a tool.</summary>
    private sealed class CallingClient() : DelegatingChatClient(new ScriptedChatClient())
    {
        public override Task<ChatResponse> GetResponseAsync(
            IEnumerable<ChatMessage> messages,
            ChatOptions? options = null,
            CancellationToken cancellationToken = default) => Task.FromResult(
                new ChatResponse(new ChatMessage(ChatRole.Assistant, [new FunctionCallContent("1", "first_tool")])));
    }

    private sealed class CountingGenerator : IEmbeddingGenerator<string, Embedding<float>>
    {
        public List<string> Texts { get; } = [];

        public static float[] Of(string text) => [text.Length / 3f, -0.1f, float.Epsilon];

        public Task<GeneratedEmbeddings<Embedding<float>>> GenerateAsync(
            IEnumerable<string> values,
            EmbeddingGenerationOptions? options = null,
            CancellationToken cancellationToken = default)
        {
            List<string> texts = [.. values];
            Texts.AddRange(texts);
            return Task.FromResult(
                new GeneratedEmbeddings<Embedding<float>>(texts.Select(text => new Embedding<float>(Of(text)))));
        }

        public object? GetService(Type serviceType, object? serviceKey = null) => null;

        public void Dispose()
        {
        }
    }
}
