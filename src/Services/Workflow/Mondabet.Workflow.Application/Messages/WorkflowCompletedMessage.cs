// See the note in Mondabet.Leave.Infrastructure/Consumers/WorkflowCompletedMessage.cs —
// this is the Workflow-side compiled copy of the exact same contract (same namespace,
// same shape). Keep both in sync if the contract ever changes.
namespace Mondabet.Leave.Infrastructure.Consumers;

public record WorkflowCompletedMessage(Guid EntityId, bool Approved, string? Comment);
