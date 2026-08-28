using MediatR;
using Mondabet.Attendance.Application.Commands.CreateShift;
using Mondabet.Attendance.Application.DTOs;
using Mondabet.Attendance.Application.Interfaces;
using Mondabet.Shared.Domain;

namespace Mondabet.Attendance.Application.Queries.GetShift;

public record GetShiftQuery(Guid Id) : IRequest<Result<ShiftDto>>;

public class GetShiftQueryHandler : IRequestHandler<GetShiftQuery, Result<ShiftDto>>
{
    private readonly IShiftRepository _repo;
    public GetShiftQueryHandler(IShiftRepository repo) => _repo = repo;

    public async Task<Result<ShiftDto>> Handle(GetShiftQuery request, CancellationToken ct)
    {
        var shift = await _repo.GetByIdAsync(request.Id, ct);
        return shift is null
            ? Error.NotFound("Shift", request.Id)
            : CreateShiftCommandHandler.ToDto(shift);
    }
}
