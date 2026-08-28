import '../../domain/entities/leave_request.dart';

class LeaveModel extends LeaveRequest {
  const LeaveModel({
    required super.id,
    required super.type,
    required super.status,
    required super.fromDate,
    required super.toDate,
    super.reason,
    super.attachmentUrl,
    required super.createdAt,
  });

  // BUG FIX: the backend's LeaveDto uses "leaveType"/"startDate"/"endDate" — this used
  // to read "type"/"fromDate"/"toDate", which don't exist in the real response, so every
  // field silently fell back to defaults (or threw, for the required DateTime ones)
  // instead of showing the actual leave data. "endDate" is nullable on the backend
  // (permission/excuse leaves may only carry a start date + time window), so it falls
  // back to startDate rather than crashing on a null DateTime.parse. There is no
  // "attachmentUrl" on LeaveDto — attachments are fetched separately via
  // GET /leaves/{id}/attachments — so this stays null here by design.
  factory LeaveModel.fromJson(Map<String, dynamic> json) => LeaveModel(
        id: json['id'] as String,
        type: _parseType(json['leaveType'] as int),
        status: _parseStatus(json['status'] as int),
        fromDate: DateTime.parse(json['startDate'] as String),
        toDate: DateTime.parse((json['endDate'] ?? json['startDate']) as String),
        reason: json['reason'] as String?,
        attachmentUrl: json['attachmentUrl'] as String?,
        createdAt: DateTime.parse(json['createdAt'] as String),
      );

  static LeaveType _parseType(int v) => switch (v) {
        1 => LeaveType.vacation,
        2 => LeaveType.permission,
        _ => LeaveType.excuse,
      };

  static LeaveStatus _parseStatus(int v) => switch (v) {
        2 => LeaveStatus.approved,
        3 => LeaveStatus.rejected,
        _ => LeaveStatus.pending,
      };
}
