using FluentAssertions;
using MassTransit;
using Moq;
using Mondabet.Leave.Infrastructure.Consumers;
using Mondabet.Workflow.Application.Commands.AdvanceWorkflow;
using Mondabet.Workflow.Application.DTOs;
using Mondabet.Workflow.Application.Interfaces;
using Mondabet.Workflow.Domain.Entities;
using Mondabet.Shared.Application;
using Xunit;

namespace Mondabet.Workflow.Application.Tests.Commands.AdvanceWorkflow;

/// <summary>
/// First test coverage for the Workflow service (previously zero). Covers the core
/// multi-step approval state machine: advancing through intermediate steps, completing
/// on the final step, rejecting at any step, refusing to touch an instance that has
/// already finished (Completed/Rejected are terminal states), and that
/// WorkflowCompletedMessage is published on — and only on — a terminal outcome (this is
/// what lets Leave-svc's WorkflowCompletedConsumer reflect the decision back onto the
/// originating LeaveRequest).
/// </summary>
public class AdvanceWorkflowCommandHandlerTests
{
    private readonly Mock<IWorkflowInstanceRepository> _repo = new();
    private readonly Mock<IUnitOfWork> _uow = new();
    private readonly Mock<IPublishEndpoint> _publishEndpoint = new();

    private AdvanceWorkflowCommandHandler CreateHandler()
        => new(_repo.Object, _uow.Object, _publishEndpoint.Object);

    private static WorkflowInstance CreateInstance(int totalSteps, int currentStep = 1)
    {
        var instance = WorkflowInstance.Create(Guid.NewGuid(), Guid.NewGuid(), totalSteps);
        for (var i = 1; i < currentStep; i++) instance.Advance();
        return instance;
    }

    [Fact]
    public async Task Handle_ApprovedOnIntermediateStep_MovesToNextStepAndStaysInProgress()
    {
        var instance = CreateInstance(totalSteps: 3, currentStep: 1);
        _repo.Setup(r => r.GetByIdAsync(instance.Id, default)).ReturnsAsync(instance);

        var handler = CreateHandler();
        var result = await handler.Handle(
            new AdvanceWorkflowCommand(instance.Id, new AdvanceWorkflowDto(Approved: true)), default);

        result.IsSuccess.Should().BeTrue();
        result.Value!.Status.Should().Be(WorkflowInstanceStatus.InProgress);
        result.Value!.CurrentStep.Should().Be(2);
        _uow.Verify(u => u.SaveChangesAsync(default), Times.Once);

        // Not a terminal outcome yet — nothing should be published back to Leave-svc.
        _publishEndpoint.Verify(
            p => p.Publish(It.IsAny<WorkflowCompletedMessage>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Handle_ApprovedOnFinalStep_CompletesTheInstanceAndPublishesOutcome()
    {
        var instance = CreateInstance(totalSteps: 2, currentStep: 2);
        _repo.Setup(r => r.GetByIdAsync(instance.Id, default)).ReturnsAsync(instance);

        var handler = CreateHandler();
        var result = await handler.Handle(
            new AdvanceWorkflowCommand(instance.Id, new AdvanceWorkflowDto(Approved: true)), default);

        result.IsSuccess.Should().BeTrue();
        result.Value!.Status.Should().Be(WorkflowInstanceStatus.Completed);
        // Step count itself doesn't advance past TotalSteps once completed.
        result.Value!.CurrentStep.Should().Be(2);

        _publishEndpoint.Verify(
            p => p.Publish(It.IsAny<WorkflowCompletedMessage>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Handle_Rejected_MarksInstanceRejectedRegardlessOfStepAndPublishesOutcome()
    {
        var instance = CreateInstance(totalSteps: 3, currentStep: 1);
        _repo.Setup(r => r.GetByIdAsync(instance.Id, default)).ReturnsAsync(instance);

        var handler = CreateHandler();
        var result = await handler.Handle(
            new AdvanceWorkflowCommand(
                instance.Id, new AdvanceWorkflowDto(Approved: false, Comment: "Not eligible")),
            default);

        result.IsSuccess.Should().BeTrue();
        result.Value!.Status.Should().Be(WorkflowInstanceStatus.Rejected);
        _publishEndpoint.Verify(
            p => p.Publish(It.IsAny<WorkflowCompletedMessage>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Handle_InstanceAlreadyCompleted_ReturnsConflictAndDoesNotMutate()
    {
        var instance = CreateInstance(totalSteps: 1, currentStep: 1);
        instance.Advance(); // -> Completed
        _repo.Setup(r => r.GetByIdAsync(instance.Id, default)).ReturnsAsync(instance);

        var handler = CreateHandler();
        var result = await handler.Handle(
            new AdvanceWorkflowCommand(instance.Id, new AdvanceWorkflowDto(Approved: true)), default);

        result.IsSuccess.Should().BeFalse();
        result.Error!.Code.Should().Be("Conflict");
        _repo.Verify(r => r.Update(It.IsAny<WorkflowInstance>()), Times.Never);
        _uow.Verify(u => u.SaveChangesAsync(default), Times.Never);
    }

    [Fact]
    public async Task Handle_InstanceAlreadyRejected_ReturnsConflict()
    {
        var instance = CreateInstance(totalSteps: 3, currentStep: 1);
        instance.Reject();
        _repo.Setup(r => r.GetByIdAsync(instance.Id, default)).ReturnsAsync(instance);

        var handler = CreateHandler();
        var result = await handler.Handle(
            new AdvanceWorkflowCommand(instance.Id, new AdvanceWorkflowDto(Approved: true)), default);

        result.IsSuccess.Should().BeFalse();
        result.Error!.Code.Should().Be("Conflict");
    }

    [Fact]
    public async Task Handle_InstanceNotFound_ReturnsNotFound()
    {
        var missingId = Guid.NewGuid();
        _repo.Setup(r => r.GetByIdAsync(missingId, default)).ReturnsAsync((WorkflowInstance?)null);

        var handler = CreateHandler();
        var result = await handler.Handle(
            new AdvanceWorkflowCommand(missingId, new AdvanceWorkflowDto(Approved: true)), default);

        result.IsSuccess.Should().BeFalse();
        result.Error!.Code.Should().Be("NotFound");
    }
}
