import 'dart:math' as math;

import 'package:flutter/material.dart';
import 'package:flutter/services.dart';

import '../api/parallelme_api.dart';
import 'editor_vida.dart' show corVida, iconeVida;

const _espaco = Color(0xFF080D19);
const _nevoa = Color(0xFFB5C4DA);

/// Keeps a semantic, keyboard-accessible list of portals alongside the map.
class AtlasMultiverso extends StatelessWidget {
  const AtlasMultiverso({
    super.key,
    required this.vidas,
    required this.abrir,
    required this.selecionar,
    this.selecionada,
  });

  final List<Dados> vidas;
  final ValueChanged<Dados> abrir;
  final ValueChanged<Object?> selecionar;
  final Object? selecionada;

  @override
  Widget build(BuildContext context) {
    final indice = vidas.indexWhere((vida) => vida['vidaId'] == selecionada);
    final atual = indice < 0 ? 0 : indice;
    final vida = vidas.isEmpty ? null : vidas[atual];
    final nome = vida?['nome'] as String?;
    final cor = corVida(vida?['cor']);
    final reduzir = MediaQuery.disableAnimationsOf(context);

    void irPara(int i) {
      if (i >= 0 && i < vidas.length) {
        selecionar(vidas[i]['vidaId']);
      }
    }

    return CallbackShortcuts(
      bindings: {
        const SingleActivator(LogicalKeyboardKey.arrowLeft): () =>
            irPara(atual - 1),
        const SingleActivator(LogicalKeyboardKey.arrowRight): () =>
            irPara(atual + 1),
      },
      child: Focus(
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.stretch,
          children: [
            MolduraAtlas(
              cor: cor,
              semente: (vida?['vidaId'] ?? 'atlas').toString(),
              child: GestureDetector(
                behavior: HitTestBehavior.opaque,
                excludeFromSemantics: true,
                onHorizontalDragEnd: vidas.length < 2
                    ? null
                    : (detalhes) {
                        final velocidade = detalhes.primaryVelocity ?? 0;
                        if (velocidade.abs() > 100) {
                          irPara(atual + (velocidade < 0 ? 1 : -1));
                        }
                      },
                child: Padding(
                  padding: const EdgeInsets.fromLTRB(18, 20, 18, 24),
                  child: Column(
                    children: [
                      Align(
                        alignment: Alignment.centerLeft,
                        child: Text(
                          'Atlas',
                          style: Theme.of(context).textTheme.labelLarge
                              ?.copyWith(color: _nevoa, letterSpacing: 2),
                        ),
                      ),
                      SizedBox(
                        height: 192,
                        child: Stack(
                          fit: StackFit.expand,
                          children: [
                            Center(
                              child: AnimatedSwitcher(
                                duration: reduzir
                                    ? Duration.zero
                                    : const Duration(milliseconds: 240),
                                child: Semantics(
                                  key: ValueKey(vida?['vidaId']),
                                  button: vida != null,
                                  label: nome == null
                                      ? 'Atlas sem realidades'
                                      : 'Entrar em $nome',
                                  child: Material(
                                    color: Colors.transparent,
                                    shape: const CircleBorder(),
                                    clipBehavior: Clip.antiAlias,
                                    child: InkWell(
                                      customBorder: const CircleBorder(),
                                      onTap: vida == null
                                          ? null
                                          : () => abrir(vida),
                                      child: SizedBox.square(
                                        dimension: 112,
                                        child: Icon(
                                          vida == null
                                              ? Icons.auto_awesome_outlined
                                              : iconeVida(vida['icone']),
                                          color: Colors.white,
                                          size: 44,
                                        ),
                                      ),
                                    ),
                                  ),
                                ),
                              ),
                            ),
                            if (atual > 0)
                              Align(
                                alignment: Alignment.centerLeft,
                                child: _vizinha(
                                  vidas[atual - 1],
                                  () => irPara(atual - 1),
                                ),
                              ),
                            if (atual + 1 < vidas.length)
                              Align(
                                alignment: Alignment.centerRight,
                                child: _vizinha(
                                  vidas[atual + 1],
                                  () => irPara(atual + 1),
                                ),
                              ),
                          ],
                        ),
                      ),
                      Semantics(
                        liveRegion: true,
                        child: Text(
                          nome ?? 'Seu Multiverso está começando',
                          textAlign: TextAlign.center,
                          style: Theme.of(context).textTheme.headlineMedium
                              ?.copyWith(color: Colors.white),
                        ),
                      ),
                      if (vida != null) ...[
                        const SizedBox(height: 6),
                        Text(
                          vida['statusVida'] == 2
                              ? 'Realidade inativa'
                              : vida['souProprietario'] == true
                              ? 'Minha realidade'
                              : 'Realidade compartilhada',
                          textAlign: TextAlign.center,
                          style: const TextStyle(color: _nevoa),
                        ),
                        const SizedBox(height: 16),
                        FilledButton.icon(
                          onPressed: () => abrir(vida),
                          icon: const Icon(Icons.arrow_outward_rounded),
                          label: const Text('Entrar'),
                          style: FilledButton.styleFrom(
                            backgroundColor: const Color(0xFFDAE8FF),
                            foregroundColor: _espaco,
                          ),
                        ),
                      ],
                    ],
                  ),
                ),
              ),
            ),
            if (vidas.length > 1) ...[
              const SizedBox(height: 14),
              Wrap(
                alignment: WrapAlignment.center,
                spacing: 8,
                runSpacing: 8,
                children: [
                  for (final (i, item) in vidas.indexed)
                    ChoiceChip(
                      label: Text(item['nome'] as String),
                      avatar: Icon(iconeVida(item['icone']), size: 18),
                      selected: i == atual,
                      onSelected: (_) => irPara(i),
                    ),
                ],
              ),
            ],
          ],
        ),
      ),
    );
  }

  Widget _vizinha(Dados vida, VoidCallback sintonizar) {
    final cor = Color.lerp(corVida(vida['cor']), Colors.white, .42)!;
    return IconButton.outlined(
      tooltip: "Selecionar ${vida['nome']}",
      onPressed: sintonizar,
      style: IconButton.styleFrom(
        backgroundColor: _espaco,
        foregroundColor: cor,
        side: BorderSide(color: cor.withValues(alpha: .66)),
      ),
      icon: Icon(iconeVida(vida['icone'])),
    );
  }
}

class MolduraAtlas extends StatelessWidget {
  const MolduraAtlas({
    super.key,
    required this.cor,
    required this.semente,
    required this.child,
    this.centro = .34,
  });

  final Color cor;
  final String semente;
  final Widget child;
  final double centro;

  @override
  Widget build(BuildContext context) => ClipRRect(
    borderRadius: BorderRadius.circular(24),
    child: CustomPaint(painter: _Orbita(cor, semente, centro), child: child),
  );
}

class _Orbita extends CustomPainter {
  const _Orbita(this.cor, this.semente, this.centro);

  final Color cor;
  final String semente;
  final double centro;

  @override
  void paint(Canvas canvas, Size size) {
    final area = Offset.zero & size;
    final origem = Offset(size.width / 2, size.height * centro);
    final raio = math.min(size.width * .44, 190.0);
    final seed = semente.codeUnits.fold(17, (valor, ativo) {
      return (valor * 31 + ativo) & 0x7fffffff;
    });
    final random = math.Random(seed);
    final brilho = Color.lerp(cor, const Color(0xFF829EFF), .35)!;
    canvas.drawRect(
      area,
      Paint()
        ..shader = RadialGradient(
          colors: [
            Color.alphaBlend(brilho.withValues(alpha: .27), _espaco),
            _espaco,
          ],
        ).createShader(Rect.fromCircle(center: origem, radius: raio * 1.8)),
    );
    final grade = Paint()
      ..color = const Color(0xFF60749B).withValues(alpha: .12)
      ..strokeWidth = 1;
    for (double x = origem.dx % 28; x < size.width; x += 28) {
      canvas.drawLine(Offset(x, 0), Offset(x, size.height), grade);
    }
    for (double y = origem.dy % 28; y < size.height; y += 28) {
      canvas.drawLine(Offset(0, y), Offset(size.width, y), grade);
    }
    for (var i = 0; i < 86; i++) {
      final estrela = Offset(
        size.width * random.nextDouble(),
        size.height * random.nextDouble(),
      );
      canvas.drawCircle(
        estrela,
        i % 9 == 0 ? 1.45 : .65,
        Paint()..color = Colors.white.withValues(alpha: .13 + (i % 6) * .07),
      );
    }
    final anel = Paint()
      ..style = PaintingStyle.stroke
      ..strokeWidth = 1;
    for (final fator in [.48, .67, .92, 1.18]) {
      anel.color = brilho.withValues(alpha: fator == .48 ? .34 : .19);
      canvas.drawCircle(origem, raio * fator, anel);
    }
    canvas.save();
    canvas.translate(origem.dx, origem.dy);
    canvas.rotate(-.36);
    final elipse = Rect.fromCenter(
      center: Offset.zero,
      width: raio * 2.4,
      height: raio * .79,
    );
    anel.color = brilho.withValues(alpha: .4);
    canvas.drawOval(elipse, anel);
    for (var i = 0; i < 4; i++) {
      final angulo = random.nextDouble() * math.pi * 2;
      final ponto = Offset(
        math.cos(angulo) * elipse.width / 2,
        math.sin(angulo) * elipse.height / 2,
      );
      canvas.drawCircle(
        ponto,
        8,
        Paint()..color = brilho.withValues(alpha: .14),
      );
      canvas.drawCircle(ponto, 2, Paint()..color = Colors.white);
    }
    canvas.restore();
  }

  @override
  bool shouldRepaint(_Orbita oldDelegate) =>
      oldDelegate.cor != cor ||
      oldDelegate.semente != semente ||
      oldDelegate.centro != centro;
}

class PortaAtlas extends StatelessWidget {
  const PortaAtlas({
    super.key,
    required this.icone,
    required this.cor,
    required this.titulo,
    required this.abrir,
  });

  final IconData icone;
  final Color cor;
  final String titulo;
  final VoidCallback abrir;

  @override
  Widget build(BuildContext context) {
    final tom = Color.lerp(cor, Colors.white, .3)!;
    return Semantics(
      button: true,
      child: Material(
        color: _espaco,
        borderRadius: BorderRadius.circular(18),
        clipBehavior: Clip.antiAlias,
        child: Ink(
          decoration: BoxDecoration(
            gradient: LinearGradient(
              colors: [
                Color.alphaBlend(tom.withValues(alpha: .17), _espaco),
                _espaco,
              ],
            ),
            border: Border.all(color: tom.withValues(alpha: .48)),
            borderRadius: BorderRadius.circular(18),
          ),
          child: InkWell(
            onTap: abrir,
            child: Padding(
              padding: const EdgeInsets.all(16),
              child: Row(
                children: [
                  Icon(icone, color: tom, size: 27),
                  const SizedBox(width: 12),
                  Expanded(
                    child: Text(
                      titulo,
                      style: Theme.of(context).textTheme.titleMedium?.copyWith(
                        color: Colors.white,
                        fontWeight: FontWeight.w600,
                      ),
                    ),
                  ),
                  const SizedBox(width: 8),
                  Icon(Icons.arrow_outward_rounded, size: 19, color: tom),
                ],
              ),
            ),
          ),
        ),
      ),
    );
  }
}
