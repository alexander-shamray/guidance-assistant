using Common.Application;

namespace GuidanceAssistant.Core.Asking;

public sealed record AskQuery(string Question) : IQuery<Result<AskResponse>>;
