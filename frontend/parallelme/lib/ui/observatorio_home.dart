import 'dart:math' as math;
import 'dart:ui' show lerpDouble;

import 'package:flutter/material.dart';
import 'package:flutter/scheduler.dart' show TickerCanceled;

typedef DestinoObservatorio = ({
String nome,
IconData icone,
Color cor,
Future<void> Function() abrir,
});

const _pasta = 'assets/observatorio';
const _azul = Color(0xFF7AE7FF);
const _escuro = Color(0xFF091425);
const _centro = Offset(.5, .73);
const _coordenadas = [
  Offset(.18, .35),
  Offset(.82, .35),
  Offset(.80, .65),
  Offset(.20, .65),
];

class ObservatorioHome extends StatefulWidget {
  const ObservatorioHome({
    super.key,
    required this.nome,
    required this.realidades,
    required this.missoes,
    required this.abrirPerfil,
    this.simulador,
    this.criar,
  });

  final String nome;
  final List<DestinoObservatorio> realidades;
  final DestinoObservatorio missoes;
  final VoidCallback abrirPerfil;
  final DestinoObservatorio? simulador;
  final VoidCallback? criar;

  @override
  State<ObservatorioHome> createState() => _ObservatorioHomeState();
}

class _ObservatorioHomeState extends State<ObservatorioHome>
    with TickerProviderStateMixin {
  late final _pulso = AnimationController(
    vsync: this,
    duration: const Duration(seconds: 6),
  );
  late final _viagem = AnimationController(
    vsync: this,
    duration: const Duration(milliseconds: 1120),
  );
  int _pagina = 0;
  Offset? _destino;

  @override
  void didChangeDependencies() {
    super.didChangeDependencies();
    if (MediaQuery.disableAnimationsOf(context)) {
      _pulso.stop();
      _pulso.value = .63;
    } else if (!_pulso.isAnimating) {
      _pulso.repeat();
    }
  }

  @override
  void dispose() {
    _pulso.dispose();
    _viagem.dispose();
    super.dispose();
  }

  Future<void> _atravessar(Offset ponto, DestinoObservatorio entrada) async {
    if (_destino != null) return;
    final reduzir = MediaQuery.disableAnimationsOf(context);
    setState(() => _destino = ponto);
    try {
      if (!reduzir) await _viagem.forward(from: 0).orCancel;
      if (mounted) await entrada.abrir();
    } on TickerCanceled {
      // A saída da Home cancela a travessia pendente.
    } finally {
      if (mounted) setState(() => _destino = null);
    }
  }

  @override
  Widget build(BuildContext context) {
    final grupos = math.max(
      1,
      (widget.realidades.length / _coordenadas.length).ceil(),
    );
    final pagina = math.min(_pagina, grupos - 1);
    final mostradas = widget.realidades
        .skip(pagina * _coordenadas.length)
        .take(_coordenadas.length)
        .toList(growable: false);
    final marcadores = <(Offset, DestinoObservatorio)>[
      for (final (i, realidade) in mostradas.indexed)
        (_coordenadas[i], realidade),
      if (widget.simulador case final simulador?)
        (const Offset(.5, .225), simulador),
      (const Offset(.5, .865), widget.missoes),
    ];

    return LayoutBuilder(
      builder: (context, area) {
        final largura = area.maxWidth;
        final compacta = largura < 490;
        final altura = (MediaQuery.sizeOf(context).height * .66)
            .clamp(420.0, 585.0)
            .toDouble();
        final cena = Size(largura, altura);
        final larguraPortal = math.min(
          largura,
          (largura * .33).clamp(77.0, 147.0).toDouble(),
        );
        return Column(
          crossAxisAlignment: CrossAxisAlignment.stretch,
          children: [
            Semantics(
              container: true,
              label: 'Mapa do Observatório',
              child: SizedBox(
                height: altura,
                child: ClipRRect(
                  borderRadius: BorderRadius.circular(22),
                  child: Stack(
                    fit: StackFit.expand,
                    children: [
                      const ColoredBox(color: _escuro),
                      Image.asset(
                        // '$_pasta/fundo.webp',
                        MediaQuery.orientationOf(context) == Orientation.portrait
                            ? '$_pasta/fundoVertical.webp'
                            : '$_pasta/fundo.webp',
                        fit: BoxFit.cover,
                        excludeFromSemantics: true,
                      ),
                      const DecoratedBox(
                        decoration: BoxDecoration(
                          gradient: LinearGradient(
                            begin: Alignment.topCenter,
                            end: Alignment.bottomCenter,
                            stops: [0, .31, .62, 1],
                            colors: [
                              Color(0xAA030611),
                              Color(0x2B030611),
                              Color(0x0A030611),
                              Color(0xA8030611),
                            ],
                          ),
                        ),
                      ),
                      CustomPaint(
                        painter: _Trilhas(marcadores.map((m) => m.$1).toList()),
                      ),
                      Positioned(
                        left: 14,
                        right: 14,
                        top: 15,
                        child: Semantics(
                          header: true,
                          child: Text(
                            'Uma vida. Infinitas possibilidades.',
                            textAlign: TextAlign.center,
                            maxLines: 2,
                            overflow: TextOverflow.ellipsis,
                            style: TextStyle(
                              color: Colors.white,
                              fontFamily: 'Orbitron',
                              fontSize: compacta ? 14 : 21,
                              fontWeight: FontWeight.w700,
                              shadows: const [
                                Shadow(color: Colors.black, blurRadius: 12),
                              ],
                            ),
                          ),
                        ),
                      ),
                      for (final (ponto, entrada) in marcadores)
                        Positioned(
                          left: (ponto.dx * largura - larguraPortal / 2)
                              .clamp(0.0, largura - larguraPortal)
                              .toDouble(),
                          top: ponto.dy * altura - (compacta ? 27 : 34),
                          width: larguraPortal,
                          child: _Passagem(
                            entrada: entrada,
                            pulso: _pulso,
                            compacto: compacta,
                            abrir: _destino == null
                                ? () => _atravessar(ponto, entrada)
                                : null,
                          ),
                        ),
                      if (widget.realidades.isEmpty)
                        Positioned(
                          top: altura * .15,
                          left: 20,
                          right: 20,
                          child: const Text(
                            'Seus portais aparecem aqui quando você tiver realidades.',
                            textAlign: TextAlign.center,
                            style: TextStyle(color: Colors.white),
                          ),
                        ),
                      AnimatedBuilder(
                        animation: _viagem,
                        builder: (context, _) => _avatar(cena, compacta),
                      ),
                    ],
                  ),
                ),
              ),
            ),
            const SizedBox(height: 10),
            Wrap(
              alignment: WrapAlignment.center,
              crossAxisAlignment: WrapCrossAlignment.center,
              spacing: 8,
              runSpacing: 5,
              children: [
                if (grupos > 1) ...[
                  IconButton(
                    tooltip: 'Grupo anterior de portais',
                    icon: const Icon(Icons.chevron_left),
                    onPressed: pagina > 0 && _destino == null
                        ? () => setState(() => _pagina = pagina - 1)
                        : null,
                  ),
                  Text('Portais ${pagina + 1} de $grupos'),
                  IconButton(
                    tooltip: 'Próximo grupo de portais',
                    icon: const Icon(Icons.chevron_right),
                    onPressed: pagina + 1 < grupos && _destino == null
                        ? () => setState(() => _pagina = pagina + 1)
                        : null,
                  ),
                ],
                if (widget.criar case final criar?)
                  FilledButton.icon(
                    onPressed: _destino == null ? criar : null,
                    icon: const Icon(Icons.add_rounded),
                    label: const Text('Criar realidade'),
                  ),
                OutlinedButton.icon(
                  onPressed: _destino == null ? widget.abrirPerfil : null,
                  icon: const Icon(Icons.person_outline),
                  label: const Text('Minha conta'),
                ),
              ],
            ),
          ],
        );
      },
    );
  }

  Widget _avatar(Size cena, bool compacto) {
    // final altura = cena.height * (compacto ? .35 : .39);
    final altura = cena.height * (compacto ? .35 : .39) * 0.5;
    final largura = altura * 71 / 239;
    final alvo = _destino;
    final t = alvo == null ? 0.0 : _viagem.value;
    final anda = Curves.easeInOutCubic.transform(
      (t / .67).clamp(0.0, 1.0).toDouble(),
    );
    final gesto = Curves.easeOut.transform(
      ((t - .67) / .16).clamp(0.0, 1.0).toDouble(),
    );
    final paraEsquerda = alvo != null && alvo.dx < .49;
    final chegada = alvo == null
        ? _centro
        : Offset(
      alvo.dx + (paraEsquerda ? .075 : -.075),
      (alvo.dy + .17).clamp(.41, .95).toDouble(),
    );
    final ponto = Offset.lerp(_centro, chegada, anda)!;
    final passo = t < .67 ? math.sin(anda * math.pi * 6).abs() * 4 : 0.0;
    final braco = largura * .282;

    Widget imagemBraco(bool esquerda) => Transform.rotate(
      angle: esquerda == paraEsquerda ? gesto * (esquerda ? 1.25 : -1.25) : 0,
      alignment: FractionalOffset(esquerda ? .72 : .28, .12),
      child: Image.asset(
        esquerda ? '$_pasta/braco-esquerdo.png' : '$_pasta/braco-direito.png',
        width: braco,
        excludeFromSemantics: true,
      ),
    );

    return Positioned(
      left: ponto.dx * cena.width - largura / 2,
      top: ponto.dy * cena.height - altura - passo,
      width: largura,
      height: altura,
      child: IgnorePointer(
        child: ExcludeSemantics(
          child: Stack(
            clipBehavior: Clip.none,
            children: [
              Positioned(
                bottom: -5,
                left: -9,
                right: -9,
                height: 12,
                child: DecoratedBox(
                  decoration: BoxDecoration(
                    borderRadius: BorderRadius.circular(30),
                    gradient: const RadialGradient(
                      colors: [Color(0xB37AE7FF), Color(0x007AE7FF)],
                    ),
                  ),
                ),
              ),
              Image.asset(
                '$_pasta/avatar.png',
                height: altura,
                fit: BoxFit.contain,
                excludeFromSemantics: true,
              ),
              Positioned(
                top: altura * .192,
                right: largura * .718,
                child: imagemBraco(true),
              ),
              Positioned(
                top: altura * .192,
                left: largura * .718,
                child: imagemBraco(false),
              ),
              Positioned(
                top: altura + 5,
                left: -45,
                right: -45,
                child: Text(
                  alvo == null
                      ? '${widget.nome} · Realidade 0'
                      : 'Em travessia',
                  maxLines: 1,
                  overflow: TextOverflow.ellipsis,
                  textAlign: TextAlign.center,
                  style: const TextStyle(
                    color: Colors.white,
                    fontSize: 10,
                    shadows: [Shadow(blurRadius: 7, color: Colors.black)],
                  ),
                ),
              ),
            ],
          ),
        ),
      ),
    );
  }
}

class _Passagem extends StatelessWidget {
  const _Passagem({
    required this.entrada,
    required this.pulso,
    required this.compacto,
    required this.abrir,
  });

  final DestinoObservatorio entrada;
  final Animation<double> pulso;
  final bool compacto;
  final VoidCallback? abrir;

  @override
  Widget build(BuildContext context) {
    final diametro = compacto ? 53.0 : 68.0;
    return Material(
      color: Colors.transparent,
      child: InkWell(
        onTap: abrir,
        borderRadius: BorderRadius.circular(12),
        child: Column(
          mainAxisSize: MainAxisSize.min,
          children: [
            AnimatedBuilder(
              animation: pulso,
              child: Icon(entrada.icone, color: Colors.white),
              builder: (context, icone) {
                final halo = lerpDouble(.12, .76, pulso.value)!;
                return Container(
                  width: diametro,
                  height: diametro,
                  decoration: BoxDecoration(
                    shape: BoxShape.circle,
                    border: Border.all(
                      color: entrada.cor.withValues(alpha: halo),
                      width: 1.6,
                    ),
                    boxShadow: [
                      BoxShadow(
                        color: entrada.cor.withValues(alpha: halo * .67),
                        blurRadius: 18,
                        spreadRadius: 2,
                      ),
                    ],
                    gradient: RadialGradient(
                      colors: [
                        Color.alphaBlend(
                          entrada.cor.withValues(alpha: halo * .35),
                          _escuro,
                        ),
                        _escuro,
                      ],
                    ),
                  ),
                  child: Center(child: icone),
                );
              },
            ),
            const SizedBox(height: 5),
            Padding(
              padding: const EdgeInsets.symmetric(horizontal: 2),
              child: DecoratedBox(
                decoration: BoxDecoration(
                  color: _escuro.withValues(alpha: .93),
                  border: Border.all(color: entrada.cor.withValues(alpha: .60)),
                  borderRadius: BorderRadius.circular(7),
                ),
                child: Padding(
                  padding: const EdgeInsets.symmetric(
                    horizontal: 5,
                    vertical: 4,
                  ),
                  child: Text(
                    entrada.nome,
                    textAlign: TextAlign.center,
                    maxLines: 2,
                    overflow: TextOverflow.ellipsis,
                    style: const TextStyle(
                      color: Colors.white,
                      fontSize: 11,
                      fontWeight: FontWeight.w600,
                      height: 1.12,
                    ),
                  ),
                ),
              ),
            ),
          ],
        ),
      ),
    );
  }
}

class _Trilhas extends CustomPainter {
  const _Trilhas(this.pontos);

  final List<Offset> pontos;

  @override
  void paint(Canvas canvas, Size size) {
    final origem = Offset(size.width * .5, size.height * .61);
    final tinta = Paint()
      ..color = _azul.withValues(alpha: .35)
      ..strokeWidth = 1;
    for (final ponto in pontos) {
      final destino = Offset(size.width * ponto.dx, size.height * ponto.dy);
      final distancia = (destino - origem).distance;
      if (distancia <= 0) continue;
      for (double p = 0; p < distancia; p += 10) {
        final fim = math.min(p + 4, distancia);
        canvas.drawLine(
          Offset.lerp(origem, destino, p / distancia)!,
          Offset.lerp(origem, destino, fim / distancia)!,
          tinta,
        );
      }
    }
  }

  @override
  bool shouldRepaint(covariant _Trilhas antigo) {
    if (pontos.length != antigo.pontos.length) return true;
    for (var i = 0; i < pontos.length; i++) {
      if (pontos[i] != antigo.pontos[i]) return true;
    }
    return false;
  }
}




// import 'dart:math' as math;
// import 'dart:ui' show lerpDouble;
//
// import 'package:flutter/material.dart';
// import 'package:flutter/scheduler.dart' show TickerCanceled;
//
// typedef DestinoObservatorio = ({
//   String nome,
//   IconData icone,
//   Color cor,
//   Future<void> Function() abrir,
// });
//
// const _pasta = 'assets/observatorio';
// const _azul = Color(0xFF7AE7FF);
// const _escuro = Color(0xFF091425);
// const _centro = Offset(.5, .73);
// const _coordenadas = [
//   Offset(.18, .35),
//   Offset(.82, .35),
//   Offset(.80, .65),
//   Offset(.20, .65),
// ];
//
// class ObservatorioHome extends StatefulWidget {
//   const ObservatorioHome({
//     super.key,
//     required this.nome,
//     required this.realidades,
//     required this.missoes,
//     required this.abrirPerfil,
//     this.simulador,
//     this.criar,
//   });
//
//   final String nome;
//   final List<DestinoObservatorio> realidades;
//   final DestinoObservatorio missoes;
//   final VoidCallback abrirPerfil;
//   final DestinoObservatorio? simulador;
//   final VoidCallback? criar;
//
//   @override
//   State<ObservatorioHome> createState() => _ObservatorioHomeState();
// }
//
// class _ObservatorioHomeState extends State<ObservatorioHome>
//     with TickerProviderStateMixin {
//   late final _pulso = AnimationController(
//     vsync: this,
//     duration: const Duration(seconds: 6),
//   );
//   late final _viagem = AnimationController(
//     vsync: this,
//     duration: const Duration(milliseconds: 1120),
//   );
//   int _pagina = 0;
//   Offset? _destino;
//
//   @override
//   void didChangeDependencies() {
//     super.didChangeDependencies();
//     if (MediaQuery.disableAnimationsOf(context)) {
//       _pulso.stop();
//       _pulso.value = .63;
//     } else if (!_pulso.isAnimating) {
//       _pulso.repeat();
//     }
//   }
//
//   @override
//   void dispose() {
//     _pulso.dispose();
//     _viagem.dispose();
//     super.dispose();
//   }
//
//   Future<void> _atravessar(Offset ponto, DestinoObservatorio entrada) async {
//     if (_destino != null) return;
//     final reduzir = MediaQuery.disableAnimationsOf(context);
//     setState(() => _destino = ponto);
//     try {
//       if (!reduzir) await _viagem.forward(from: 0).orCancel;
//       if (mounted) await entrada.abrir();
//     } on TickerCanceled {
//       // A saída da Home cancela a travessia pendente.
//     } finally {
//       if (mounted) setState(() => _destino = null);
//     }
//   }
//
//   @override
//   Widget build(BuildContext context) {
//     final grupos = math.max(
//       1,
//       (widget.realidades.length / _coordenadas.length).ceil(),
//     );
//     final pagina = math.min(_pagina, grupos - 1);
//     final mostradas = widget.realidades
//         .skip(pagina * _coordenadas.length)
//         .take(_coordenadas.length)
//         .toList(growable: false);
//     final marcadores = <(Offset, DestinoObservatorio)>[
//       for (final (i, realidade) in mostradas.indexed)
//         (_coordenadas[i], realidade),
//       if (widget.simulador case final simulador?)
//         (const Offset(.5, .225), simulador),
//       (const Offset(.5, .865), widget.missoes),
//     ];
//
//     return LayoutBuilder(
//       builder: (context, area) {
//         final largura = area.maxWidth;
//         final compacta = largura < 490;
//         final altura = (MediaQuery.sizeOf(context).height * .66)
//             .clamp(420.0, 585.0)
//             .toDouble();
//         final cena = Size(largura, altura);
//         final larguraPortal = math.min(
//           largura,
//           (largura * .33).clamp(77.0, 147.0).toDouble(),
//         );
//         return Column(
//           crossAxisAlignment: CrossAxisAlignment.stretch,
//           children: [
//             Semantics(
//               container: true,
//               label: 'Mapa do Observatório',
//               child: SizedBox(
//                 height: altura,
//                 child: ClipRRect(
//                   borderRadius: BorderRadius.circular(22),
//                   child: Stack(
//                     fit: StackFit.expand,
//                     children: [
//                       const ColoredBox(color: _escuro),
//                       Image.asset(
//                         //'$_pasta/fundo.webp',
//                         MediaQuery.orientationOf(context) == Orientation.portrait
//                         ? '$_pasta/fundoVertical.webp'
//                         : '$_pasta/fundo.webp',
//                         fit: BoxFit.cover,
//                         excludeFromSemantics: true,
//                       ),
//                       const DecoratedBox(
//                         decoration: BoxDecoration(
//                           gradient: LinearGradient(
//                             begin: Alignment.topCenter,
//                             end: Alignment.bottomCenter,
//                             stops: [0, .31, .62, 1],
//                             colors: [
//                               Color(0xAA030611),
//                               Color(0x2B030611),
//                               Color(0x0A030611),
//                               Color(0xA8030611),
//                             ],
//                           ),
//                         ),
//                       ),
//                       CustomPaint(
//                         painter: _Trilhas(marcadores.map((m) => m.$1).toList()),
//                       ),
//                       Positioned(
//                         left: 14,
//                         right: 14,
//                         top: 15,
//                         child: Semantics(
//                           header: true,
//                           child: Text(
//                             'Uma vida. Infinitas possibilidades.',
//                             textAlign: TextAlign.center,
//                             maxLines: 2,
//                             overflow: TextOverflow.ellipsis,
//                             style: TextStyle(
//                               color: Colors.white,
//                               fontFamily: 'Orbitron',
//                               fontSize: compacta ? 14 : 21,
//                               fontWeight: FontWeight.w700,
//                               shadows: const [
//                                 Shadow(color: Colors.black, blurRadius: 12),
//                               ],
//                             ),
//                           ),
//                         ),
//                       ),
//                       for (final (ponto, entrada) in marcadores)
//                         Positioned(
//                           left: (ponto.dx * largura - larguraPortal / 2)
//                               .clamp(0.0, largura - larguraPortal)
//                               .toDouble(),
//                           top: ponto.dy * altura - (compacta ? 27 : 34),
//                           width: larguraPortal,
//                           child: _Passagem(
//                             entrada: entrada,
//                             pulso: _pulso,
//                             compacto: compacta,
//                             abrir: _destino == null
//                                 ? () => _atravessar(ponto, entrada)
//                                 : null,
//                           ),
//                         ),
//                       if (widget.realidades.isEmpty)
//                         Positioned(
//                           top: altura * .15,
//                           left: 20,
//                           right: 20,
//                           child: const Text(
//                             'Seus portais aparecem aqui quando você tiver realidades.',
//                             textAlign: TextAlign.center,
//                             style: TextStyle(color: Colors.white),
//                           ),
//                         ),
//                       AnimatedBuilder(
//                         animation: _viagem,
//                         builder: (context, _) => _avatar(cena, compacta),
//                       ),
//                     ],
//                   ),
//                 ),
//               ),
//             ),
//             const SizedBox(height: 10),
//             Wrap(
//               alignment: WrapAlignment.center,
//               crossAxisAlignment: WrapCrossAlignment.center,
//               spacing: 8,
//               runSpacing: 5,
//               children: [
//                 if (grupos > 1) ...[
//                   IconButton(
//                     tooltip: 'Grupo anterior de portais',
//                     icon: const Icon(Icons.chevron_left),
//                     onPressed: pagina > 0 && _destino == null
//                         ? () => setState(() => _pagina = pagina - 1)
//                         : null,
//                   ),
//                   Text('Portais ${pagina + 1} de $grupos'),
//                   IconButton(
//                     tooltip: 'Próximo grupo de portais',
//                     icon: const Icon(Icons.chevron_right),
//                     onPressed: pagina + 1 < grupos && _destino == null
//                         ? () => setState(() => _pagina = pagina + 1)
//                         : null,
//                   ),
//                 ],
//                 if (widget.criar case final criar?)
//                   FilledButton.icon(
//                     onPressed: _destino == null ? criar : null,
//                     icon: const Icon(Icons.add_rounded),
//                     label: const Text('Criar realidade'),
//                   ),
//                 OutlinedButton.icon(
//                   onPressed: _destino == null ? widget.abrirPerfil : null,
//                   icon: const Icon(Icons.person_outline),
//                   label: const Text('Minha conta'),
//                 ),
//               ],
//             ),
//           ],
//         );
//       },
//     );
//   }
//
//   Widget _avatar(Size cena, bool compacto) {
//     final altura = cena.height * (compacto ? .35 : .39);
//     final largura = altura * 71 / 239;
//     final alvo = _destino;
//     final t = alvo == null ? 0.0 : _viagem.value;
//     final anda = Curves.easeInOutCubic.transform(
//       (t / .67).clamp(0.0, 1.0).toDouble(),
//     );
//     final gesto = Curves.easeOut.transform(
//       ((t - .67) / .16).clamp(0.0, 1.0).toDouble(),
//     );
//     final paraEsquerda = alvo != null && alvo.dx < .49;
//     final chegada = alvo == null
//         ? _centro
//         : Offset(
//             alvo.dx + (paraEsquerda ? .075 : -.075),
//             (alvo.dy + .17).clamp(.41, .95).toDouble(),
//           );
//     final ponto = Offset.lerp(_centro, chegada, anda)!;
//     final passo = t < .67 ? math.sin(anda * math.pi * 6).abs() * 4 : 0.0;
//     final braco = largura * .282;
//
//     Widget imagemBraco(bool esquerda) => Transform.rotate(
//       angle: esquerda == paraEsquerda ? gesto * (esquerda ? 1.25 : -1.25) : 0,
//       alignment: FractionalOffset(esquerda ? .72 : .28, .12),
//       child: Image.asset(
//         esquerda ? '$_pasta/braco-esquerdo.png' : '$_pasta/braco-direito.png',
//         width: braco,
//         excludeFromSemantics: true,
//       ),
//     );
//
//     return Positioned(
//       left: ponto.dx * cena.width - largura / 2,
//       top: ponto.dy * cena.height - altura - passo,
//       width: largura,
//       height: altura,
//       child: IgnorePointer(
//         child: ExcludeSemantics(
//           child: Stack(
//             clipBehavior: Clip.none,
//             children: [
//               Positioned(
//                 bottom: -5,
//                 left: -9,
//                 right: -9,
//                 height: 12,
//                 child: DecoratedBox(
//                   decoration: BoxDecoration(
//                     borderRadius: BorderRadius.circular(30),
//                     gradient: const RadialGradient(
//                       colors: [Color(0xB37AE7FF), Color(0x007AE7FF)],
//                     ),
//                   ),
//                 ),
//               ),
//               Image.asset(
//                 '$_pasta/avatar.png',
//                 height: altura,
//                 fit: BoxFit.contain,
//                 excludeFromSemantics: true,
//               ),
//               Positioned(
//                 top: altura * .192,
//                 right: largura * .718,
//                 child: imagemBraco(true),
//               ),
//               Positioned(
//                 top: altura * .192,
//                 left: largura * .718,
//                 child: imagemBraco(false),
//               ),
//               Positioned(
//                 top: altura + 5,
//                 left: -45,
//                 right: -45,
//                 child: Text(
//                   alvo == null
//                       ? '${widget.nome} · Realidade 0'
//                       : 'Em travessia',
//                   maxLines: 1,
//                   overflow: TextOverflow.ellipsis,
//                   textAlign: TextAlign.center,
//                   style: const TextStyle(
//                     color: Colors.white,
//                     fontSize: 10,
//                     shadows: [Shadow(blurRadius: 7, color: Colors.black)],
//                   ),
//                 ),
//               ),
//             ],
//           ),
//         ),
//       ),
//     );
//   }
// }
//
// class _Passagem extends StatelessWidget {
//   const _Passagem({
//     required this.entrada,
//     required this.pulso,
//     required this.compacto,
//     required this.abrir,
//   });
//
//   final DestinoObservatorio entrada;
//   final Animation<double> pulso;
//   final bool compacto;
//   final VoidCallback? abrir;
//
//   @override
//   Widget build(BuildContext context) {
//     final diametro = compacto ? 53.0 : 68.0;
//     return Material(
//       color: Colors.transparent,
//       child: InkWell(
//         onTap: abrir,
//         borderRadius: BorderRadius.circular(12),
//         child: Column(
//           mainAxisSize: MainAxisSize.min,
//           children: [
//             AnimatedBuilder(
//               animation: pulso,
//               child: Icon(entrada.icone, color: Colors.white),
//               builder: (context, icone) {
//                 final halo = lerpDouble(.12, .76, pulso.value)!;
//                 return Container(
//                   width: diametro,
//                   height: diametro,
//                   decoration: BoxDecoration(
//                     shape: BoxShape.circle,
//                     border: Border.all(
//                       color: entrada.cor.withValues(alpha: halo),
//                       width: 1.6,
//                     ),
//                     boxShadow: [
//                       BoxShadow(
//                         color: entrada.cor.withValues(alpha: halo * .67),
//                         blurRadius: 18,
//                         spreadRadius: 2,
//                       ),
//                     ],
//                     gradient: RadialGradient(
//                       colors: [
//                         Color.alphaBlend(
//                           entrada.cor.withValues(alpha: halo * .35),
//                           _escuro,
//                         ),
//                         _escuro,
//                       ],
//                     ),
//                   ),
//                   child: Center(child: icone),
//                 );
//               },
//             ),
//             const SizedBox(height: 5),
//             Padding(
//               padding: const EdgeInsets.symmetric(horizontal: 2),
//               child: DecoratedBox(
//                 decoration: BoxDecoration(
//                   color: _escuro.withValues(alpha: .93),
//                   border: Border.all(color: entrada.cor.withValues(alpha: .60)),
//                   borderRadius: BorderRadius.circular(7),
//                 ),
//                 child: Padding(
//                   padding: const EdgeInsets.symmetric(
//                     horizontal: 5,
//                     vertical: 4,
//                   ),
//                   child: Text(
//                     entrada.nome,
//                     textAlign: TextAlign.center,
//                     maxLines: 2,
//                     overflow: TextOverflow.ellipsis,
//                     style: const TextStyle(
//                       color: Colors.white,
//                       fontSize: 11,
//                       fontWeight: FontWeight.w600,
//                       height: 1.12,
//                     ),
//                   ),
//                 ),
//               ),
//             ),
//           ],
//         ),
//       ),
//     );
//   }
// }
//
// class _Trilhas extends CustomPainter {
//   const _Trilhas(this.pontos);
//
//   final List<Offset> pontos;
//
//   @override
//   void paint(Canvas canvas, Size size) {
//     final origem = Offset(size.width * .5, size.height * .61);
//     final tinta = Paint()
//       ..color = _azul.withValues(alpha: .35)
//       ..strokeWidth = 1;
//     for (final ponto in pontos) {
//       final destino = Offset(size.width * ponto.dx, size.height * ponto.dy);
//       final distancia = (destino - origem).distance;
//       if (distancia <= 0) continue;
//       for (double p = 0; p < distancia; p += 10) {
//         final fim = math.min(p + 4, distancia);
//         canvas.drawLine(
//           Offset.lerp(origem, destino, p / distancia)!,
//           Offset.lerp(origem, destino, fim / distancia)!,
//           tinta,
//         );
//       }
//     }
//   }
//
//   @override
//   bool shouldRepaint(covariant _Trilhas antigo) {
//     if (pontos.length != antigo.pontos.length) return true;
//     for (var i = 0; i < pontos.length; i++) {
//       if (pontos[i] != antigo.pontos[i]) return true;
//     }
//     return false;
//   }
// }
