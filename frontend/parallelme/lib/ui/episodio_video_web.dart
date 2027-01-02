import 'dart:async';
import 'dart:js_interop';
import 'dart:js_interop_unsafe';
import 'dart:typed_data';
import 'dart:ui' as ui;

import 'package:web/web.dart' as web;

import '../api/parallelme_api.dart';
import 'episodio_roteiro.dart';
import 'episodio_video_modelo.dart';

Future<VideoEpisodio> exportarEpisodio(
  RoteiroEpisodio roteiro,
  ui.Image fundo, {
  required bool Function() cancelada,
  required void Function(double) progredir,
}) async {
  const formatos = [
    'video/mp4;codecs=avc1.42001f',
    'video/webm;codecs=vp8',
    'video/webm;codecs=vp9',
    'video/mp4',
    'video/webm',
  ];
  final formato = globalContext.has('MediaRecorder')
      ? formatos
            .where((tipo) => web.MediaRecorder.isTypeSupported(tipo))
            .firstOrNull
      : null;
  if (formato == null) {
    throw const ApiFalha(
      'Este navegador não oferece gravação de vídeo. Abra o ParallelMe em outro navegador ou no celular.',
    );
  }
  final tela = web.HTMLCanvasElement()
    ..width = larguraEpisodio
    ..height = alturaEpisodio;
  final canvas = tela.getContext('2d') as web.CanvasRenderingContext2D;
  Future<void> desenhar(int quadro) async {
    final pixels = await pixelsEpisodio(roteiro, fundo, quadro);
    final imagem = web.ImageData(
      Uint8ClampedList.view(
        pixels.buffer,
        pixels.offsetInBytes,
        pixels.lengthInBytes,
      ).toJS,
      larguraEpisodio,
      alturaEpisodio.toJS,
    );
    canvas.putImageData(imagem, 0, 0);
  }

  await desenhar(0);
  if (cancelada()) throw const ExportacaoEpisodioCancelada();
  late final web.MediaStream stream;
  try {
    stream = tela.captureStream(fpsEpisodio);
  } catch (_) {
    throw const ApiFalha(
      'A captura de vídeo está indisponível neste navegador.',
    );
  }

  web.MediaRecorder? gravador;
  try {
    final recorder = web.MediaRecorder(
      stream,
      web.MediaRecorderOptions(mimeType: formato, videoBitsPerSecond: 1200000),
    );
    gravador = recorder;
    final partes = <web.Blob>[];
    final fim = Completer<void>();
    String? erro;
    recorder.ondataavailable = ((web.Event evento) {
      final parte = (evento as web.BlobEvent).data;
      if (parte.size > 0) partes.add(parte);
    }).toJS;
    recorder.onerror = ((web.Event _) {
      erro = 'O navegador interrompeu a gravação.';
      if (!fim.isCompleted) fim.complete();
    }).toJS;
    recorder.onstop = ((web.Event _) {
      if (!fim.isCompleted) fim.complete();
    }).toJS;

    recorder.start(500);
    final relogio = Stopwatch()..start();
    for (var quadro = 0; quadro < roteiro.quadros; quadro++) {
      if (cancelada()) throw const ExportacaoEpisodioCancelada();
      if (erro != null) throw ApiFalha(erro!);
      await desenhar(quadro);
      progredir((quadro + 1) / roteiro.quadros);
      final alvo = Duration(
        microseconds: (quadro + 1) * 1000000 ~/ fpsEpisodio,
      );
      final restante = alvo - relogio.elapsed;
      if (restante > Duration.zero) await Future<void>.delayed(restante);
    }

    recorder.stop();
    await fim.future.timeout(const Duration(seconds: 12));
    if (erro != null) throw ApiFalha(erro!);
    if (cancelada()) throw const ExportacaoEpisodioCancelada();
    if (partes.isEmpty) {
      throw const ApiFalha('O navegador não gerou o arquivo de vídeo.');
    }
    final mp4 = recorder.mimeType.startsWith('video/mp4');
    final mime = mp4 ? 'video/mp4' : 'video/webm';
    final blob = web.Blob(partes.toJS, web.BlobPropertyBag(type: mime));
    final dados = (await blob.arrayBuffer().toDart).toDart.asUint8List();
    return VideoEpisodio(dados, mp4 ? 'mp4' : 'webm', mime);
  } finally {
    if (gravador != null && gravador.state != 'inactive') gravador.stop();
    for (final trilha in stream.getTracks().toDart) {
      trilha.stop();
    }
  }
}
