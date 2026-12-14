import 'dart:math' as math;

import 'package:flutter/material.dart';

import '../api/parallelme_api.dart';

const fundo = Color(0xFF030612);
const painel = Color(0xFF0D1427);
const ciano = Color(0xFF41C4FF);
const violeta = Color(0xFFB871FF);
const mutado = Color(0xFF9DB2D9);
const borda = Color(0xFF263552);

ThemeData temaParallelMe() {
  final tema = ThemeData(
    useMaterial3: true,
    brightness: Brightness.dark,
    fontFamily: 'Inter',
    colorScheme: const ColorScheme.dark(
      primary: ciano,
      onPrimary: Color(0xFF031521),
      secondary: violeta,
      surface: painel,
      onSurface: Color(0xFFEEF4FF),
      onSurfaceVariant: mutado,
      outline: borda,
      error: Color(0xFFFF9AAE),
    ),
    scaffoldBackgroundColor: fundo,
    inputDecorationTheme: InputDecorationTheme(
      filled: true,
      fillColor: const Color(0xFF091122),
      prefixIconColor: mutado,
      border: OutlineInputBorder(borderRadius: BorderRadius.circular(14)),
      enabledBorder: OutlineInputBorder(
        borderRadius: BorderRadius.circular(14),
        borderSide: const BorderSide(color: borda),
      ),
    ),
    cardTheme: const CardThemeData(
      color: painel,
      elevation: 0,
      margin: EdgeInsets.zero,
      shape: RoundedRectangleBorder(
        borderRadius: BorderRadius.all(Radius.circular(20)),
        side: BorderSide(color: borda),
      ),
    ),
    appBarTheme: const AppBarTheme(backgroundColor: fundo, elevation: 0),
    filledButtonTheme: FilledButtonThemeData(
      style: FilledButton.styleFrom(
        minimumSize: const Size(48, 49),
        shape: RoundedRectangleBorder(borderRadius: BorderRadius.circular(14)),
      ),
    ),
  );
  return tema.copyWith(
    textTheme: tema.textTheme.copyWith(
      headlineLarge: tema.textTheme.headlineLarge?.copyWith(
        fontFamily: 'Orbitron',
        fontWeight: FontWeight.w700,
        height: 1.25,
      ),
      headlineMedium: tema.textTheme.headlineMedium?.copyWith(
        fontFamily: 'Orbitron',
        fontWeight: FontWeight.w700,
        height: 1.25,
      ),
    ),
  );
}

class MarcaParallelMe extends StatelessWidget {
  const MarcaParallelMe({super.key});

  @override
  Widget build(BuildContext context) => const Row(
    mainAxisSize: MainAxisSize.min,
    children: [
      Icon(Icons.all_inclusive_rounded, color: ciano, size: 32),
      SizedBox(width: 10),
      Text(
        'ParallelMe',
        style: TextStyle(
          fontFamily: 'Orbitron',
          fontSize: 16,
          fontWeight: FontWeight.w700,
        ),
      ),
    ],
  );
}

class ArteOrbital extends StatelessWidget {
  const ArteOrbital({super.key, this.alinhamento = Alignment.center});

  final Alignment alinhamento;

  @override
  Widget build(BuildContext context) => ExcludeSemantics(
    child: RepaintBoundary(
      child: CustomPaint(
        painter: _PinturaOrbital(alinhamento),
        size: Size.infinite,
      ),
    ),
  );
}

class _PinturaOrbital extends CustomPainter {
  const _PinturaOrbital(this.alinhamento);

  final Alignment alinhamento;

  @override
  void paint(Canvas canvas, Size size) {
    final centro = alinhamento.alongSize(size);
    final raio = math.min(size.width, size.height) * .32;
    if (raio <= 0) return;
    final area = Offset.zero & size;
    final paint = Paint();
    final rng = math.Random(42);

    paint.shader = RadialGradient(
      colors: [
        violeta.withValues(alpha: .24),
        const Color(0xFF091629),
        Colors.transparent,
      ],
      stops: const [0, .54, 1],
    ).createShader(Rect.fromCircle(center: centro, radius: raio * 2.3));
    canvas.drawRect(area, paint);
    paint.shader = null;

    for (var indice = 0; indice < 95; indice++) {
      final ponto = Offset(
        rng.nextDouble() * size.width,
        rng.nextDouble() * size.height,
      );
      paint.color = (indice % 4 == 0 ? ciano : Colors.white).withValues(
        alpha: .15 + rng.nextDouble() * .45,
      );
      canvas.drawCircle(ponto, rng.nextDouble() * 1.25 + .2, paint);
    }

    canvas.save();
    canvas.translate(centro.dx, centro.dy);
    canvas.rotate(-.42);
    paint.style = PaintingStyle.stroke;
    for (var aro = 1; aro <= 4; aro++) {
      final r = raio * (.6 + aro * .27);
      paint.color = (aro.isEven ? violeta : ciano).withValues(
        alpha: .14 + aro * .06,
      );
      paint.strokeWidth = aro == 3 ? 1.5 : .7;
      canvas.drawOval(
        Rect.fromCenter(center: Offset.zero, width: r * 2, height: r),
        paint,
      );
    }
    paint.style = PaintingStyle.fill;
    const pontos = [(.61, -.29), (-1.14, -.38), (1.36, .38), (-.16, .47)];
    for (final (x, y) in pontos) {
      final centroPonto = Offset(x * raio, y * raio);
      paint.color = ciano.withValues(alpha: .12);
      canvas.drawCircle(centroPonto, 8, paint);
      paint.color = y < 0 ? ciano : violeta;
      canvas.drawCircle(centroPonto, 2.6, paint);
    }
    canvas.restore();

    paint.shader = RadialGradient(
      colors: [
        const Color(0xFFEBDEFF),
        violeta,
        ciano.withValues(alpha: .4),
        Colors.transparent,
      ],
      stops: const [0, .18, .42, 1],
    ).createShader(Rect.fromCircle(center: centro, radius: raio * .5));
    canvas.drawCircle(centro, raio * .5, paint);
    paint.shader = null;
    paint.color = const Color(0xFFDAEDFF).withValues(alpha: .8);
    paint.strokeWidth = .8;
    canvas.drawLine(
      centro - Offset(raio * .29, 0),
      centro + Offset(raio * .29, 0),
      paint,
    );
    canvas.drawLine(
      centro - Offset(0, raio * .21),
      centro + Offset(0, raio * .21),
      paint,
    );
  }

  @override
  bool shouldRepaint(covariant _PinturaOrbital oldDelegate) =>
      alinhamento != oldDelegate.alinhamento;
}

class PainelCosmos extends StatelessWidget {
  const PainelCosmos({
    super.key,
    required this.child,
    this.padding = const EdgeInsets.all(24),
  });

  final Widget child;
  final EdgeInsetsGeometry padding;

  @override
  Widget build(BuildContext context) => Card(
    child: Padding(padding: padding, child: child),
  );
}

class Aviso extends StatelessWidget {
  const Aviso(this.texto, {super.key, this.erro = false});

  final String texto;
  final bool erro;

  @override
  Widget build(BuildContext context) {
    final cor = erro ? Theme.of(context).colorScheme.error : ciano;
    return Semantics(
      liveRegion: true,
      child: Container(
        padding: const EdgeInsets.all(13),
        decoration: BoxDecoration(
          color: cor.withValues(alpha: .08),
          borderRadius: BorderRadius.circular(12),
          border: Border.all(color: cor.withValues(alpha: .3)),
        ),
        child: Row(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Icon(
              erro ? Icons.error_outline_rounded : Icons.info_outline_rounded,
              color: cor,
              size: 21,
            ),
            const SizedBox(width: 10),
            Expanded(child: Text(texto)),
          ],
        ),
      ),
    );
  }
}

class AcaoPrincipal extends StatelessWidget {
  const AcaoPrincipal(
    this.rotulo, {
    super.key,
    required this.acao,
    this.ocupado = false,
  });

  final String rotulo;
  final VoidCallback? acao;
  final bool ocupado;

  @override
  Widget build(BuildContext context) => FilledButton(
    onPressed: ocupado ? null : acao,
    child: ocupado
        ? const SizedBox.square(
            dimension: 20,
            child: CircularProgressIndicator(strokeWidth: 2),
          )
        : Text(rotulo),
  );
}

String erroVisivel(Object? erro) => erro is ApiFalha
    ? erro.mensagem
    : 'Não foi possível concluir a solicitação.';

String? obrigatorio(String? valor) =>
    valor == null || valor.trim().isEmpty ? 'Preencha este campo.' : null;

String diaIso(DateTime dia) =>
    '${dia.year.toString().padLeft(4, '0')}-'
    '${dia.month.toString().padLeft(2, '0')}-${dia.day.toString().padLeft(2, '0')}';

class Leitura<T> extends StatelessWidget {
  const Leitura({
    super.key,
    required this.futuro,
    required this.recarregar,
    required this.montar,
  });

  final Future<T> futuro;
  final VoidCallback recarregar;
  final Widget Function(T dados) montar;

  @override
  Widget build(BuildContext context) => FutureBuilder<T>(
    future: futuro,
    builder: (context, estado) {
      if (estado.connectionState != ConnectionState.done) {
        return const Center(child: CircularProgressIndicator());
      }
      if (estado.hasError) {
        return Center(
          child: SingleChildScrollView(
            padding: const EdgeInsets.all(24),
            child: ConstrainedBox(
              constraints: const BoxConstraints(maxWidth: 540),
              child: Column(
                mainAxisSize: MainAxisSize.min,
                children: [
                  Aviso(erroVisivel(estado.error), erro: true),
                  const SizedBox(height: 12),
                  OutlinedButton.icon(
                    onPressed: recarregar,
                    icon: const Icon(Icons.refresh_rounded),
                    label: const Text('Tentar novamente'),
                  ),
                ],
              ),
            ),
          ),
        );
      }
      return montar(estado.data as T);
    },
  );
}

class ColunaCentral extends StatelessWidget {
  const ColunaCentral({super.key, required this.children, this.largura = 1040});

  final List<Widget> children;
  final double largura;

  @override
  Widget build(BuildContext context) => SafeArea(
    top: false,
    child: ListView(
      padding: const EdgeInsets.symmetric(horizontal: 20, vertical: 24),
      children: [
        Center(
          child: ConstrainedBox(
            constraints: BoxConstraints(maxWidth: largura),
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.stretch,
              children: children,
            ),
          ),
        ),
      ],
    ),
  );
}

class Paginacao extends StatelessWidget {
  const Paginacao({
    super.key,
    required this.pagina,
    required this.temProxima,
    required this.ir,
  });

  final int pagina;
  final bool temProxima;
  final ValueChanged<int> ir;

  @override
  Widget build(BuildContext context) => Wrap(
    alignment: WrapAlignment.end,
    crossAxisAlignment: WrapCrossAlignment.center,
    spacing: 12,
    children: [
      TextButton(
        onPressed: pagina > 1 ? () => ir(pagina - 1) : null,
        child: const Text('Anterior'),
      ),
      Text('Página $pagina'),
      TextButton(
        onPressed: temProxima ? () => ir(pagina + 1) : null,
        child: const Text('Próxima'),
      ),
    ],
  );
}

class ListaPaginada extends StatefulWidget {
  const ListaPaginada({
    super.key,
    required this.api,
    required this.rota,
    required this.vazia,
    required this.montar,
    this.cabecalho = const [],
    this.versao = 0,
  });

  final ParallelMeApi api;
  final String rota;
  final String vazia;
  final Widget Function(List<Dados> itens) montar;
  final List<Widget> cabecalho;
  final int versao;

  @override
  State<ListaPaginada> createState() => _ListaPaginadaState();
}

class _ListaPaginadaState extends State<ListaPaginada> {
  static const _tamanhoPagina = 30;
  int _pagina = 1;
  late Future<List<Dados>> _dados = _carregar();

  Future<List<Dados>> _carregar() {
    final uri = Uri.parse(widget.rota);
    return widget.api.listar(
      uri
          .replace(
            queryParameters: {...uri.queryParameters, 'pagina': '$_pagina'},
          )
          .toString(),
    );
  }

  void _ir(int pagina) => setState(() {
    _pagina = pagina;
    _dados = _carregar();
  });

  @override
  void didUpdateWidget(covariant ListaPaginada oldWidget) {
    super.didUpdateWidget(oldWidget);
    if (oldWidget.rota != widget.rota || oldWidget.versao != widget.versao) {
      if (oldWidget.rota != widget.rota) _pagina = 1;
      _dados = _carregar();
    }
  }

  @override
  Widget build(BuildContext context) => FutureBuilder(
    future: _dados,
    builder: (context, estado) => ColunaCentral(
      largura: 960,
      children: [
        ...widget.cabecalho,
        if (estado.connectionState != ConnectionState.done)
          const Center(
            child: Padding(
              padding: EdgeInsets.all(24),
              child: CircularProgressIndicator(),
            ),
          )
        else if (estado.hasError) ...[
          Aviso(erroVisivel(estado.error), erro: true),
          const SizedBox(height: 8),
          Align(
            alignment: Alignment.centerLeft,
            child: OutlinedButton.icon(
              onPressed: () => _ir(_pagina),
              icon: const Icon(Icons.refresh_rounded),
              label: const Text('Tentar novamente'),
            ),
          ),
        ] else if (estado.hasData) ...[
          if (estado.data!.isEmpty)
            Aviso(_pagina == 1 ? widget.vazia : 'Não há mais resultados.')
          else
            widget.montar(estado.data!),
          if (_pagina > 1 || estado.data!.length >= _tamanhoPagina)
            Paginacao(
              pagina: _pagina,
              temProxima:
                  _pagina < 10000 && estado.data!.length >= _tamanhoPagina,
              ir: _ir,
            ),
        ],
      ],
    ),
  );
}
