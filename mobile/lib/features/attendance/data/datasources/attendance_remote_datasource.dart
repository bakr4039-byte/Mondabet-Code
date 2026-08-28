import 'package:dio/dio.dart';

import '../models/attendance_model.dart';
import '../models/shift_model.dart';

abstract class AttendanceRemoteDataSource {
  Future<ShiftModel?> getCurrentShift();
  Future<AttendanceModel> checkIn({
    required String shiftId,
    required double lat,
    required double lng,
    required String deviceId,
  });
  Future<AttendanceModel> checkOut(String recordId);
  Future<List<AttendanceModel>> getMyAttendance({DateTime? from, DateTime? to});
}

class AttendanceRemoteDataSourceImpl implements AttendanceRemoteDataSource {
  final Dio _dio;
  AttendanceRemoteDataSourceImpl(this._dio);

  @override
  Future<ShiftModel?> getCurrentShift() async {
    final resp = await _dio.get<Map<String, dynamic>>('/shifts/current');
    if (resp.data == null) return null;
    return ShiftModel.fromJson(resp.data!);
  }

  @override
  Future<AttendanceModel> checkIn({
    required String shiftId,
    required double lat,
    required double lng,
    required String deviceId,
  }) async {
    // BUG FIX: the backend's CheckInRequestDto expects "latitude"/"longitude" — this
    // used to send "lat"/"lng", which the server-side JSON binder silently ignores
    // (unknown properties), leaving Latitude/Longitude at their default of 0.0. Every
    // check-in was therefore evaluated against (0,0), not the employee's real position.
    final resp = await _dio.post<Map<String, dynamic>>(
      '/checkins',
      data: {
        'shiftId': shiftId,
        'latitude': lat,
        'longitude': lng,
        'deviceId': deviceId,
      },
    );
    return AttendanceModel.fromJson(resp.data!);
  }

  @override
  Future<AttendanceModel> checkOut(String recordId) async {
    // BUG FIX: the backend's checkout endpoint is POST /checkins/checkout (no id in the
    // path) — it derives the employee from the JWT and closes out their open check-in
    // for today. The old path (/checkins/{recordId}/checkout) doesn't exist on the
    // server, so every checkout call was failing with 404. `recordId` is kept in the
    // method signature for the caller's local UI state, but is no longer sent — the
    // backend doesn't need it.
    final resp = await _dio.post<Map<String, dynamic>>('/checkins/checkout');
    return AttendanceModel.fromJson(resp.data!);
  }

  @override
  Future<List<AttendanceModel>> getMyAttendance({DateTime? from, DateTime? to}) async {
    final resp = await _dio.get<Map<String, dynamic>>(
      '/checkins/my',
      queryParameters: {
        if (from != null) 'from': from.toIso8601String().split('T')[0],
        if (to != null) 'to': to.toIso8601String().split('T')[0],
      },
    );
    final items = (resp.data!['items'] as List)
        .map((e) => AttendanceModel.fromJson(e as Map<String, dynamic>))
        .toList();
    return items;
  }
}
