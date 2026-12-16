import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:pda_utouch2/main.dart';

void main() {
  testWidgets('UTouch 2 720x1440 high-contrast layout and tabs test', (WidgetTester tester) async {
    tester.view.physicalSize = const Size(720, 1440);
    tester.view.devicePixelRatio = 2.0;
    addTearDown(tester.view.resetPhysicalSize);
    addTearDown(tester.view.resetDevicePixelRatio);

    await tester.pumpWidget(const Utouch2WmsApp(
      initialAccount: {
        'id': 'test_admin_id',
        'username': 'admin',
        'full_name': 'Quản Trị Viên',
        'role': 'ADMIN',
      },
    ));
    await tester.pumpAndSettle();
    expect(find.text('Nhập Kho RFID'), findsNothing);
    expect(find.text('Nhập Kho'), findsNWidgets(2));
    expect(find.text('Xuất Kho'), findsOneWidget);
    expect(find.text('Kiểm Kê'), findsOneWidget);
    expect(find.text('Tìm Kiếm'), findsOneWidget);
    expect(find.text('Cài Đặt'), findsOneWidget);
    expect(find.text('Giữ cò súng để đọc thẻ RFID'), findsOneWidget);
    expect(find.text('Quét UHF'), findsNothing);

    await tester.tap(find.text('Xuất Kho'));
    await tester.pumpAndSettle();
    expect(find.text('Xuất Kho RFID'), findsNothing);
    expect(find.text('Xuất Kho'), findsNWidgets(2));
    expect(find.text('Chọn phiếu xuất kho để quét nhặt hàng'), findsOneWidget);

    await tester.tap(find.text('Kiểm Kê'));
    await tester.pumpAndSettle();
    expect(find.text('Kiểm Kê Kệ'), findsOneWidget);
    expect(find.text('Giữ cò súng để kiểm kê thẻ RFID trong ô kệ'), findsOneWidget);

    await tester.tap(find.text('Tìm Kiếm'));
    await tester.pumpAndSettle();
    expect(find.text('Tìm Kiếm Hàng'), findsOneWidget);
    expect(find.text('Tìm tên SP, SKU, ô kệ hoặc quét RFID...'), findsOneWidget);

    await tester.tap(find.text('Cài Đặt'));
    await tester.pumpAndSettle();

    expect(find.text('Cài Đặt Thiết Bị'), findsOneWidget);
    expect(find.text('Quản Trị Viên'), findsOneWidget);
    expect(find.text('@admin'), findsOneWidget);
    expect(find.text('Công suất phát RFID (UHF Power)'), findsOneWidget);
    expect(find.text('Âm báo quét thẻ (Tít tít)'), findsOneWidget);
    expect(find.text('ĐANG BẬT'), findsOneWidget);
    expect(find.text('Địa chỉ IP Máy chủ WMS (PC)'), findsOneWidget);
    expect(find.text('LƯU ĐỊA CHỈ IP & KẾT NỐI MÁY CHỦ'), findsOneWidget);

    await tester.tap(find.text('ĐANG BẬT'));
    await tester.pump(const Duration(seconds: 3));
    expect(find.text('ĐANG TẮT'), findsOneWidget);
  });

  testWidgets('UTouch 2 Login screen and input validation test', (WidgetTester tester) async {
    tester.view.physicalSize = const Size(720, 1440);
    tester.view.devicePixelRatio = 2.0;
    addTearDown(tester.view.resetPhysicalSize);
    addTearDown(tester.view.resetDevicePixelRatio);

    await tester.pumpWidget(const Utouch2WmsApp());
    await tester.pumpAndSettle();

    expect(find.text('WMS UTOUCH 2'), findsOneWidget);
    expect(find.text('ĐĂNG NHẬP NHÂN VIÊN'), findsOneWidget);
    expect(find.text('Tên đăng nhập'), findsOneWidget);
    expect(find.text('Mật khẩu'), findsOneWidget);
    expect(find.text('ĐĂNG NHẬP HỆ THỐNG'), findsOneWidget);

    await tester.tap(find.text('ĐĂNG NHẬP HỆ THỐNG'));
    await tester.pump();
    expect(find.text('Vui lòng nhập đầy đủ tên đăng nhập và mật khẩu.'), findsOneWidget);

    await tester.enterText(find.widgetWithText(TextField, 'Tên đăng nhập'), 'admin');
    await tester.enterText(find.widgetWithText(TextField, 'Mật khẩu'), '1234');
    expect(find.text('admin'), findsOneWidget);
    expect(find.text('1234'), findsOneWidget);
  });
}
