import 'dart:typed_data';

import 'package:flutter/widgets.dart';

class ReprodutorWeb extends StatelessWidget {
  const ReprodutorWeb({
    super.key,
    required Uint8List bytes,
    required String formato,
    required String nome,
    required VoidCallback falhou,
  });

  @override
  Widget build(BuildContext context) => const SizedBox.shrink();
}
