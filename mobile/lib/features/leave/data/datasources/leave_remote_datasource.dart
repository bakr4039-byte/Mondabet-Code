import 'dart:io';

import 'package:dio/dio.dart';

import '../models/leave_model.dart';
import '../../domain/entities/leave_request.dart';

abstract class LeaveRemoteDataSource {
  Future<LeaveModel> submitLeave({
    required LeaveType type,
    required DateTime fromDate,
    required DateTime toDate,
    String? reason,
    String? filePath,
  });
  Future<List<LeaveModel>> getMyLeaves({LeaveType? type, LeaveStatus? status});
}

class LeaveRemoteDataSourceImpl implements LeaveRemoteDataSource {
  final Dio _dio;
  LeaveRemoteDataSourceImpl(this._dio);

  @override
  Future<LeaveModel> submitLeave({
    required LeaveType type,
    required DateTime fromDate,
    required DateTime toDate,
    String? reason,
    String? filePath,
  }) async {
    final typeMap = {
      LeaveType.vacation: 1,
      LeaveType.permission: 2,
      LeaveType.excuse: 3,
    };

    // BUG FIX: the backend's POST /leaves endpoint binds its body as JSON
    // (SubmitLeaveDto), not multipart/form-data — sending FormData here meant the
    // server never parsed the request body at all and every submission failed. Field
    // names are now aligned with SubmitLeaveDto (leaveType/startDate/endDate/reason);
    // the bogus "employeeId": "me" field is dropped since the server always derives the
    // employee from the JWT and never reads it from the body.
    final resp = await _dio.post<Map<String, dynamic>>(
      '/leaves',
      data: {
        'leaveType': typeMap[type],
        'startDate': fromDate.toIso8601String().split('T')[0],
        'endDate': toDate.toIso8601String().split('T')[0],
        if (reason != null) 'reason': reason,
      },
    );
    final leave = LeaveModel.fromJson(resp.data!);

    // FEATURE: attachments now use a two-step pre-signed-URL flow — 1) ask the API for
    // a short-lived direct-upload URL, 2) PUT the file straight to object storage,
    // 3) tell the API the upload is done so it can record the attachment. This used to
    // be a silent no-op (the backend had no endpoint for it at all).
    if (filePath != null) {
      await _uploadAttachment(leave.id, filePath);
    }

    return leave;
  }

  Future<void> _uploadAttachment(String leaveId, String filePath) async {
    final fileName = filePath.split(Platform.pathSeparator).last;

    final urlResp = await _dio.post<Map<String, dynamic>>(
      '/leaves/$leaveId/attachments/upload-url',
      data: {'fileName': fileName},
    );
    final uploadUrl = urlResp.data!['uploadUrl'] as String;
    final objectKey = urlResp.data!['objectKey'] as String;

    // Direct upload to object storage — a fresh Dio instance so we don't send our API
    // Authorization header (or the API's baseUrl) to the storage endpoint.
    final file = File(filePath);
    await Dio().put<void>(
      uploadUrl,
      data: file.openRead(),
      options: Options(
        headers: {Headers.contentLengthHeader: await file.length()},
      ),
    );

    await _dio.post<void>(
      '/leaves/$leaveId/attachments',
      data: {'objectKey': objectKey, 'fileName': fileName},
    );
  }

  @override
  Future<List<LeaveModel>> getMyLeaves({LeaveType? type, LeaveStatus? status}) async {
    final typeMap = {
      LeaveType.vacation: 1,
      LeaveType.permission: 2,
      LeaveType.excuse: 3,
    };
    final statusMap = {
      LeaveStatus.pending: 1,
      LeaveStatus.approved: 2,
      LeaveStatus.rejected: 3,
    };

    // BUG FIX: GET /leaves/my never existed on the backend (404). The real endpoint is
    // GET /leaves — for a non-admin caller it now always scopes results to the caller's
    // own employeeId server-side (see LeaveEndpoints.cs), so this call already returns
    // exactly "my leaves" without needing a dedicated route.
    final resp = await _dio.get<Map<String, dynamic>>(
      '/leaves',
      queryParameters: {
        if (type != null) 'type': typeMap[type],
        if (status != null) 'status': statusMap[status],
      },
    );
    return (resp.data!['items'] as List)
        .map((e) => LeaveModel.fromJson(e as Map<String, dynamic>))
        .toList();
  }
}
