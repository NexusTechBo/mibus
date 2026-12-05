import 'package:path_provider/path_provider.dart';

import 'local_db.dart';

Future<LocalDb> openLocalDbFile() async {
  final directory = await getApplicationSupportDirectory();
  return LocalDb.open(directory.uri.resolve(LocalDb.fileName).toFilePath());
}
