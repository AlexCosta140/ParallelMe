import 'dart:io';
import 'dart:ui' as ui;

import 'package:flutter_quick_video_encoder/flutter_quick_video_encoder.dart';

import '../api/parallelme_api.dart';
import 'episodio_roteiro.dart';
import 'episodio_video_modelo.dart';

bool _gravando = false;

Future<VideoEpisodio> exportarEpisodio(
  RoteiroEpisodio roteiro,
  ui.Image fundo, {
  required bool Function() cancelada,
  required void Function(double) progredir,
}) async {
  if (!Platform.isAndroid && !Platform.isIOS) {
    throw const ApiFalha('Exporte pelo Android, iPhone ou navegador.');
  }
  if (_gravando) throw const ApiFalha('Uma exportação já está em andamento.');
  _gravando = true;
  Directory? temporaria;
  var aberta = false;
  try {
    temporaria = await Directory.systemTemp.createTemp('parallelme-episodio-');
    final destino = File('${temporaria.path}/episodio.mp4');
    await FlutterQuickVideoEncoder.setLogLevel(LogLevel.none);
    await FlutterQuickVideoEncoder.setup(
      width: larguraEpisodio,
      height: alturaEpisodio,
      fps: fpsEpisodio,
      videoBitrate: 1200000,
      profileLevel: ProfileLevel.any,
      audioChannels: 0,
      audioBitrate: 0,
      sampleRate: 0,
      filepath: destino.path,
    );
    aberta = true;
    for (var quadro = 0; quadro < roteiro.quadros; quadro++) {
      if (cancelada()) throw const ExportacaoEpisodioCancelada();
      final pixels = await pixelsEpisodio(roteiro, fundo, quadro);
      await FlutterQuickVideoEncoder.appendVideoFrame(pixels);
      progredir((quadro + 1) / roteiro.quadros);
    }
    aberta = false;
    await FlutterQuickVideoEncoder.finish();
    if (cancelada()) throw const ExportacaoEpisodioCancelada();
    final bytes = await destino.readAsBytes();
    if (bytes.isEmpty) {
      throw const ApiFalha('O aparelho não gerou o arquivo de vídeo.');
    }
    return VideoEpisodio(bytes, 'mp4', 'video/mp4');
  } finally {
    if (aberta) {
      try {
        await FlutterQuickVideoEncoder.finish();
      } catch (_) {
        // O arquivo temporário será descartado.
      }
    }
    try {
      await temporaria?.delete(recursive: true);
    } finally {
      _gravando = false;
    }
  }
}
