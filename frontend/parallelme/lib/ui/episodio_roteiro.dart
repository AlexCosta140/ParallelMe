import 'dart:ui' as ui;

import 'package:flutter/material.dart';
import 'package:flutter/services.dart';

const larguraEpisodio = 432;
const alturaEpisodio = 768;
const fpsEpisodio = 12;

class MarcoEpisodio {
  const MarcoEpisodio({
    required this.titulo,
    required this.descricao,
    required this.data,
  });

  final String titulo;
  final String descricao;
  final String data;
}

class CenaEpisodio {
  const CenaEpisodio(
    this.sobretitulo,
    this.titulo,
    this.descricao,
    this.segundos,
  );
  final String sobretitulo;
  final String titulo;
  final String descricao;
  final int segundos;
}

class RoteiroEpisodio {
  RoteiroEpisodio({
    required String realidade,
    required List<MarcoEpisodio> marcos,
    required bool incluirDescricoes,
  }) : cenas = [
         CenaEpisodio('CRÔNICAS DO MULTIVERSO', realidade, '', 2),
         for (final marco in marcos)
           CenaEpisodio(
             marco.data,
             _limitar(marco.titulo, 105),
             incluirDescricoes ? _limitar(marco.descricao, 155) : '',
             incluirDescricoes && marco.descricao.trim().isNotEmpty ? 5 : 4,
           ),
         const CenaEpisodio('LINHA DO TEMPO', 'ParallelMe', '', 2),
       ];

  final List<CenaEpisodio> cenas;

  int get segundos => cenas.fold(0, (total, cena) => total + cena.segundos);
  int get quadros => segundos * fpsEpisodio;
  Duration get duracao => Duration(seconds: segundos);

  ({int indice, double progresso}) posicao(double segundos) {
    var restante = segundos;
    for (var indice = 0; indice < cenas.length; indice++) {
      final duracaoCena = cenas[indice].segundos;
      if (restante < duracaoCena || indice == cenas.length - 1) {
        return (
          indice: indice,
          progresso: (restante / duracaoCena).clamp(0.0, 1.0).toDouble(),
        );
      }
      restante -= duracaoCena;
    }
    return (indice: 0, progresso: 0);
  }

  static String _limitar(String texto, int maximo) {
    final limpo = texto.trim().replaceAll(RegExp(r'\s+'), ' ');
    final escalares = limpo.runes.take(maximo + 1).toList();
    return escalares.length > maximo
        ? '${String.fromCharCodes(escalares.take(maximo)).trimRight()}…'
        : limpo;
  }
}

Future<ui.Image> abrirFundoEpisodio() async {
  final dados = await rootBundle.load('assets/observatorio/fundoVertical.webp');
  final codec = await ui.instantiateImageCodec(
    dados.buffer.asUint8List(dados.offsetInBytes, dados.lengthInBytes),
    targetWidth: larguraEpisodio,
  );
  try {
    return (await codec.getNextFrame()).image;
  } finally {
    codec.dispose();
  }
}

class QuadroEpisodio extends CustomPainter {
  QuadroEpisodio(this.roteiro, this.fundo, this.segundos);

  final RoteiroEpisodio roteiro;
  final ui.Image fundo;
  final double segundos;

  @override
  void paint(Canvas canvas, Size size) {
    canvas.save();
    canvas.scale(size.width / larguraEpisodio, size.height / alturaEpisodio);
    final area = Rect.fromLTWH(
      0,
      0,
      larguraEpisodio.toDouble(),
      alturaEpisodio.toDouble(),
    );
    final posicao = roteiro.posicao(segundos);
    final cena = roteiro.cenas[posicao.indice];
    final progresso = posicao.progresso;
    final movimento = Curves.easeInOut.transform(progresso);
    final zoom = 12 * movimento;
    canvas.save();
    canvas.clipRect(area);
    paintImage(
      canvas: canvas,
      rect: area.inflate(zoom),
      image: fundo,
      fit: BoxFit.cover,
    );
    canvas.drawRect(
      area,
      Paint()
        ..shader = ui.Gradient.linear(
          area.topCenter,
          area.bottomCenter,
          const [Color(0xcc080a1b), Color(0x99080a1b), Color(0xf0080a1b)],
          const [0, .38, 1],
        ),
    );
    final orbitas = Paint()
      ..color = const Color(0x4356e5f4)
      ..style = PaintingStyle.stroke
      ..strokeWidth = .85;
    for (var i = 0; i < 3; i++) {
      final raio = 112.0 + 19 * i + 9 * movimento;
      canvas.drawCircle(Offset(302, 144 + 16 * movimento), raio, orbitas);
    }
    canvas.restore();

    _texto(
      canvas,
      'PARALLELME',
      const Offset(28, 34),
      15,
      .82,
      peso: FontWeight.w700,
    );
    canvas.drawLine(
      const Offset(28, 66),
      const Offset(404, 66),
      Paint()..color = const Color(0x5556e5f4),
    );
    final subida =
        12 *
        (1 -
            Curves.easeOut.transform(
              (progresso * 4).clamp(0.0, 1.0).toDouble(),
            ));
    final alpha = (.35 + .65 * (progresso * 6).clamp(0.0, 1.0)).toDouble();
    final y = 338 + subida;
    _texto(
      canvas,
      cena.sobretitulo.toUpperCase(),
      Offset(28, y),
      15,
      alpha,
      cor: const Color(0xff91eef7),
      peso: FontWeight.w700,
    );
    final altura = _texto(
      canvas,
      cena.titulo,
      Offset(28, y + 30),
      38,
      alpha,
      peso: FontWeight.w700,
      linhas: 3,
    );
    if (cena.descricao.isNotEmpty) {
      _texto(
        canvas,
        cena.descricao,
        Offset(28, y + 48 + altura),
        21,
        alpha,
        linhas: 4,
      );
    }

    final legivel = (segundos / roteiro.segundos).clamp(0.0, 1.0).toDouble();
    final trilha = Rect.fromLTWH(28, 711, 376, 3);
    canvas.drawRect(trilha, Paint()..color = const Color(0x66ffffff));
    canvas.drawRect(
      Rect.fromLTWH(
        trilha.left,
        trilha.top,
        trilha.width * legivel,
        trilha.height,
      ),
      Paint()..color = const Color(0xff7cf1fa),
    );
    _texto(canvas, 'CRÔNICA DA REALIDADE', const Offset(28, 726), 12, .85);
    canvas.restore();
  }

  double _texto(
    Canvas canvas,
    String texto,
    Offset origem,
    double tamanho,
    double alpha, {
    Color cor = Colors.white,
    FontWeight peso = FontWeight.w500,
    int linhas = 1,
  }) {
    final pincel = TextPainter(
      text: TextSpan(
        text: texto,
        style: TextStyle(
          color: cor.withValues(alpha: alpha),
          fontSize: tamanho,
          height: 1.12,
          fontWeight: peso,
          fontFamily: 'Inter',
        ),
      ),
      textDirection: TextDirection.ltr,
      maxLines: linhas,
      ellipsis: '…',
    )..layout(maxWidth: larguraEpisodio - 56);
    pincel.paint(canvas, origem);
    final altura = pincel.height;
    pincel.dispose();
    return altura;
  }

  @override
  bool shouldRepaint(QuadroEpisodio anterior) =>
      anterior.segundos != segundos ||
      anterior.roteiro != roteiro ||
      anterior.fundo != fundo;
}

Future<Uint8List> pixelsEpisodio(
  RoteiroEpisodio roteiro,
  ui.Image fundo,
  int quadro,
) async {
  final registro = ui.PictureRecorder();
  QuadroEpisodio(roteiro, fundo, quadro / fpsEpisodio).paint(
    Canvas(registro),
    Size(larguraEpisodio.toDouble(), alturaEpisodio.toDouble()),
  );
  final imagem = registro.endRecording();
  try {
    final frame = await imagem.toImage(larguraEpisodio, alturaEpisodio);
    try {
      final pixels = (await frame.toByteData(
        format: ui.ImageByteFormat.rawRgba,
      ))!;
      return pixels.buffer.asUint8List(
        pixels.offsetInBytes,
        pixels.lengthInBytes,
      );
    } finally {
      frame.dispose();
    }
  } finally {
    imagem.dispose();
  }
}
