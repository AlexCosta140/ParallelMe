import 'dart:async';

import 'package:flutter/services.dart';

class RecursosTravessia {
  static const _canal = MethodChannel('parallelme/travessia');

  Future<String?> ditar() => _canal.invokeMethod<String>('ditar');

  Future<bool> ouvir(String texto) async =>
      await _canal.invokeMethod<bool>('ouvir', texto) ?? false;

  Future<bool> ativarModelo() async => false;

  Future<String?> responder(String texto) async => null;

  void pararAudio() => unawaited(
    _canal
        .invokeMethod<void>('fechar')
        .onError<PlatformException>((_, _) {})
        .onError<MissingPluginException>((_, _) {}),
  );

  void fechar() => pararAudio();
}
