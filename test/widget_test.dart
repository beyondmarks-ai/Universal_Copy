import 'package:flutter_test/flutter_test.dart';
import 'package:universal_copy_app/main.dart';

void main() {
  testWidgets('shows universal copy actions', (WidgetTester tester) async {
    await tester.pumpWidget(const UniversalCopyApp());

    expect(find.text('Universal Copy'), findsOneWidget);
    expect(find.text('Send Text'), findsOneWidget);
    expect(find.text('Image'), findsOneWidget);
    expect(find.text('Video'), findsOneWidget);
    expect(find.text('File'), findsOneWidget);
  });
}
