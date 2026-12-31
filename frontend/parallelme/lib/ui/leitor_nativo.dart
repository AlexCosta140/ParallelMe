import 'package:flutter/foundation.dart';
import 'package:flutter/services.dart';

import '../api/parallelme_api.dart';

const _canalReproducao = MethodChannel('parallelme/reproducao');

bool get reproducaoNativaDisponivel =>
    !kIsWeb &&
    (defaultTargetPlatform == TargetPlatform.android ||
        defaultTargetPlatform == TargetPlatform.iOS);

Future<void> abrirArquivoNativo(Uint8List bytes, String formato, String nome) {
  if (formato == 'application/pdf' &&
      (bytes.length < 5 ||
          bytes.length > 10 * 1024 * 1024 ||
          String.fromCharCodes(bytes.take(5)) != '%PDF-')) {
    throw const ApiFalha('O arquivo não é um PDF válido ou excede 10 MB.');
  }
  return _canalReproducao.invokeMethod<void>('abrir', {
    'bytes': bytes,
    'formato': formato,
    'nome': nome,
  });
}
