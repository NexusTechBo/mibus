import 'package:flutter_test/flutter_test.dart';
import 'package:mibus_core/mibus_core.dart';
import 'package:mibus_pasajero/src/realtime/live_session.dart';

import '../fakes.dart';

void main() {
  late FakeLiveFeed feed;
  late LiveSession session;

  setUp(() {
    feed = FakeLiveFeed();
    session = LiveSession(feed);
  });

  testWidgets('connects when the first line is joined and shares the group', (
    tester,
  ) async {
    session.join(line105, Direction.outbound);
    session.join(line105, Direction.outbound);
    await tester.pump();

    expect(feed.calls, ['join:$line105:Outbound', 'connect']);

    session.leave(line105, Direction.outbound);
    await tester.pump();
    expect(feed.joined, hasLength(1));

    session.leave(line105, Direction.outbound);
    await tester.pump();
    expect(feed.joined, isEmpty);
    await tester.pump(const Duration(seconds: 30));
  });

  testWidgets('disconnects 30 s after going to the background', (tester) async {
    session.join(line105, Direction.outbound);
    await tester.pump();

    session.setVisible(false);
    await tester.pump(const Duration(seconds: 29));
    expect(feed.calls, isNot(contains('disconnect')));

    await tester.pump(const Duration(seconds: 1));
    expect(feed.calls.last, 'disconnect');
    expect(session.paused, isTrue);

    session.setVisible(true);
    await tester.pump(const Duration(milliseconds: 999));
    expect(feed.calls.last, 'disconnect');
    await tester.pump(const Duration(milliseconds: 1));
    expect(feed.calls.last, 'reconnectNow');
    expect(feed.status, LiveFeedStatus.connected);
  });

  testWidgets('keeps the connection when coming back within the grace', (
    tester,
  ) async {
    session.join(line105, Direction.outbound);
    await tester.pump();

    session.setVisible(false);
    await tester.pump(const Duration(seconds: 10));
    session.setVisible(true);
    await tester.pump(const Duration(minutes: 1));

    expect(feed.calls, ['join:$line105:Outbound', 'connect']);
  });

  testWidgets('closes an idle connection 30 s after leaving the last line', (
    tester,
  ) async {
    session.join(line105, Direction.outbound);
    await tester.pump();
    session.leave(line105, Direction.outbound);
    await tester.pump(const Duration(seconds: 30));

    expect(feed.calls.last, 'disconnect');
    expect(session.paused, isFalse);

    session.join(line105, Direction.inbound);
    await tester.pump();
    expect(feed.calls.last, 'connect');
  });

  testWidgets('retries a failed JoinLine with backoff until a snapshot', (
    tester,
  ) async {
    session.dispose();
    session = LiveSession(feed);
    session.join(line105, Direction.outbound);
    await tester.pump();
    feed.calls.clear();

    feed.failJoin(line105, Direction.outbound);
    await tester.pump(const Duration(milliseconds: 1999));
    expect(feed.calls, isEmpty);
    await tester.pump(const Duration(milliseconds: 1));
    expect(feed.calls, ['join:$line105:Outbound']);

    feed.failJoin(line105, Direction.outbound);
    await tester.pump(const Duration(seconds: 4));
    expect(feed.calls, hasLength(1));
    await tester.pump(const Duration(seconds: 1));
    expect(feed.calls, hasLength(2));

    feed.snapshot(line105, Direction.outbound, const []);
    feed.failJoin(line105, Direction.outbound);
    await tester.pump(const Duration(seconds: 2));
    expect(feed.calls, hasLength(3));

    session.leave(line105, Direction.outbound);
    await tester.pump(const Duration(seconds: 30));
  });
}
