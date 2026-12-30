part of 'travessia.dart';

class _CenaTravessia extends StatelessWidget {
  const _CenaTravessia({
    required this.mundo,
    required this.destinos,
    required this.lembrancas,
    required this.olhar,
    required this.foco,
    required this.mover,
    required this.viajar,
    required this.revisitar,
  });

  final _Mundo mundo;
  final List<_Mundo> destinos;
  final List<_Lembranca> lembrancas;
  final Offset olhar;
  final FocusNode foco;
  final ValueChanged<Offset> mover;
  final ValueChanged<_Mundo> viajar;
  final ValueChanged<_Lembranca> revisitar;

  @override
  Widget build(BuildContext context) => LayoutBuilder(
    builder: (context, area) {
      final tamanho = Size(area.maxWidth, area.maxHeight);
      final escala = math.min(tamanho.width, tamanho.height);
      final centro = Offset(
        tamanho.width * (.5 + olhar.dx * .14),
        tamanho.height * (.42 + olhar.dy * .18),
      );
      final nos = <(Offset, Color)>[
        for (final (i, destino) in destinos.indexed)
          (
            Offset(
              (tamanho.width *
                      (.5 +
                          (i.isEven ? -1 : 1) *
                              (.31 - i ~/ 2 * .10 + olhar.dx * .14)))
                  .clamp(25, tamanho.width - 25)
                  .toDouble(),
              tamanho.height * (.47 - i ~/ 2 * .19 + olhar.dy * .11),
            ),
            destino.luz,
          ),
      ];
      final memorias = <Offset>[
        for (var i = 0; i < lembrancas.length; i++)
          Offset(
            (centro.dx + math.cos(2.6 + i * 1.04) * escala * .29)
                .clamp(25, tamanho.width - 25)
                .toDouble(),
            centro.dy + math.sin(2.6 + i * 1.04) * escala * .26 + escala * .27,
          ),
      ];
      return ClipRRect(
        borderRadius: BorderRadius.circular(22),
        child: CallbackShortcuts(
          bindings: {
            const SingleActivator(LogicalKeyboardKey.arrowLeft): () =>
                mover(const Offset(-.1, 0)),
            const SingleActivator(LogicalKeyboardKey.arrowRight): () =>
                mover(const Offset(.1, 0)),
            const SingleActivator(LogicalKeyboardKey.arrowUp): () =>
                mover(const Offset(0, -.1)),
            const SingleActivator(LogicalKeyboardKey.arrowDown): () =>
                mover(const Offset(0, .1)),
          },
          child: Focus(
            focusNode: foco,
            child: Stack(
              fit: StackFit.expand,
              children: [
                GestureDetector(
                  behavior: HitTestBehavior.opaque,
                  onTap: foco.requestFocus,
                  onHorizontalDragUpdate: (evento) =>
                      mover(Offset(evento.delta.dx / tamanho.width * 2.5, 0)),
                  child: RepaintBoundary(
                    child: CustomPaint(
                      painter: _PinturaTravessia(
                        centro: centro,
                        escala: escala,
                        mundo: mundo,
                        olhar: olhar,
                        nos: nos,
                        memorias: memorias,
                      ),
                    ),
                  ),
                ),
                Positioned(
                  top: 14,
                  left: 16,
                  right: 16,
                  child: IgnorePointer(
                    child: Text(
                      mundo.nome,
                      maxLines: 2,
                      overflow: TextOverflow.ellipsis,
                      style: const TextStyle(
                        color: _texto,
                        fontFamily: 'Orbitron',
                        fontSize: 21,
                        fontWeight: FontWeight.w700,
                        shadows: [Shadow(blurRadius: 12, color: Colors.black)],
                      ),
                    ),
                  ),
                ),
                for (final (i, destino) in destinos.indexed)
                  _MarcoTravessia(
                    ponto: nos[i].$1,
                    cor: destino.luz,
                    icone: destino.id == 0
                        ? Icons.home_outlined
                        : Icons.change_history,
                    dica: destino.id == 0
                        ? 'Voltar ao Ponto de origem'
                        : 'Atravessar para ${destino.nome}',
                    abrir: () => viajar(destino),
                  ),
                for (final (i, registro) in lembrancas.indexed)
                  _MarcoTravessia(
                    ponto: memorias[i],
                    cor: _memoriaCor,
                    icone: Icons.auto_awesome_outlined,
                    dica: 'Revisitar memória: ${registro.texto}',
                    abrir: () => revisitar(registro),
                  ),
                const Positioned(
                  left: 15,
                  right: 15,
                  bottom: 12,
                  child: IgnorePointer(
                    child: Text(
                      'Arraste para olhar ao redor',
                      style: TextStyle(color: _suave),
                    ),
                  ),
                ),
              ],
            ),
          ),
        ),
      );
    },
  );
}

class _MarcoTravessia extends StatelessWidget {
  const _MarcoTravessia({
    required this.ponto,
    required this.cor,
    required this.icone,
    required this.dica,
    required this.abrir,
  });
  final Offset ponto;
  final Color cor;
  final IconData icone;
  final String dica;
  final VoidCallback abrir;

  @override
  Widget build(BuildContext context) => Positioned(
    top: ponto.dy - 24,
    left: ponto.dx - 24,
    width: 48,
    height: 48,
    child: IconButton.outlined(
      tooltip: dica,
      onPressed: abrir,
      style: IconButton.styleFrom(
        foregroundColor: cor,
        backgroundColor: _fundo.withValues(alpha: .90),
        side: BorderSide(color: cor.withValues(alpha: .8)),
      ),
      icon: Icon(icone),
    ),
  );
}

class _PinturaTravessia extends CustomPainter {
  const _PinturaTravessia({
    required this.centro,
    required this.escala,
    required this.mundo,
    required this.olhar,
    required this.nos,
    required this.memorias,
  });

  final Offset centro;
  final double escala;
  final _Mundo mundo;
  final Offset olhar;
  final List<(Offset, Color)> nos;
  final List<Offset> memorias;

  static final _estrelas = _campoEstelar();

  static List<(double, double, double)> _campoEstelar() {
    final aleatorio = math.Random(4521);
    return List.generate(
      290,
      (_) => (
        aleatorio.nextDouble(),
        aleatorio.nextDouble(),
        aleatorio.nextDouble(),
      ),
    );
  }

  void _luzRadial(
    Canvas canvas,
    Offset ponto,
    double raio,
    Color cor,
    double alfa,
  ) {
    if (raio <= 0) return;
    final retangulo = Rect.fromCircle(center: ponto, radius: raio);
    canvas.drawRect(
      retangulo,
      Paint()
        ..shader = RadialGradient(
          colors: [
            cor.withValues(alpha: alfa),
            cor.withValues(alpha: 0),
          ],
        ).createShader(retangulo),
    );
  }

  void _portal(
    Canvas canvas,
    Offset ponto,
    double raio,
    Color cor, {
    bool principal = false,
  }) {
    _luzRadial(canvas, ponto, raio * 2, cor, principal ? .30 : .21);
    canvas.save();
    canvas.translate(ponto.dx, ponto.dy);
    canvas.rotate(.42 + olhar.dx * .28);
    final arco = Paint()..style = PaintingStyle.stroke;
    for (final proporcao in [.82, .99, 1.18, 1.41]) {
      arco
        ..color = cor.withValues(alpha: proporcao < 1 ? .64 : .28)
        ..strokeWidth = proporcao < 1 ? 1.4 : .8;
      canvas.drawOval(
        Rect.fromCenter(
          center: Offset.zero,
          width: raio * proporcao * 2,
          height: raio * proporcao * 1.55,
        ),
        arco,
      );
    }
    for (var i = 0; i < 28; i++) {
      final fator = 1.07 + i % 4 * .045;
      arco
        ..color = cor.withValues(alpha: i % 4 == 0 ? .68 : .35)
        ..strokeWidth = i % 4 == 0 ? 2 : 1;
      canvas.drawArc(
        Rect.fromCenter(
          center: Offset.zero,
          width: raio * fator * 2,
          height: raio * fator * 1.55,
        ),
        i / 28 * math.pi * 2,
        .08 + i % 3 * .04,
        false,
        arco,
      );
    }
    if (principal) {
      _luzRadial(canvas, Offset.zero, raio * .6, Colors.white, .72);
      for (final (x, y, intensidade) in _estrelas.take(128)) {
        final ponto = Offset((x - .5) * raio * 1.44, (y - .5) * raio * .96);
        if (ponto.distance > raio * .76) continue;
        canvas.drawCircle(
          ponto,
          .4 + intensidade,
          Paint()
            ..color = Colors.white.withValues(alpha: .24 + intensidade * .52),
        );
      }
    }
    canvas.restore();
  }

  @override
  void paint(Canvas canvas, Size size) {
    if (escala <= 0) return;
    canvas.drawRect(
      Offset.zero & size,
      Paint()
        ..shader = const LinearGradient(
          begin: Alignment.topCenter,
          end: Alignment.bottomCenter,
          colors: [Color(0xFF060815), Color(0xFF14213D), Color(0xFF070A18)],
        ).createShader(Offset.zero & size),
    );
    _luzRadial(canvas, centro, escala * 1.18, mundo.cor, .28);
    _luzRadial(
      canvas,
      Offset(size.width * .81, size.height * .23),
      escala * .85,
      mundo.luz,
      .19,
    );
    final estrela = Paint();
    for (final (x, y, z) in _estrelas) {
      estrela.color = Colors.white.withValues(alpha: .2 + z * .53);
      canvas.drawCircle(
        Offset(((x - olhar.dx * z * .21) % 1) * size.width, y * size.height),
        .40 + z * 1.2,
        estrela,
      );
    }
    final horizonte = size.height * (.57 + olhar.dy * .13);
    final grade = Paint()
      ..strokeWidth = .8
      ..color = mundo.luz.withValues(alpha: .24);
    for (var i = -13; i <= 13; i++) {
      canvas.drawLine(
        Offset(centro.dx + i * 9, horizonte),
        Offset(size.width * .5 + i * size.width * .16, size.height),
        grade,
      );
    }
    for (var i = 0; i <= 11; i++) {
      final y = horizonte + (size.height - horizonte) * math.pow(i / 11, 2);
      canvas.drawLine(Offset(0, y), Offset(size.width, y), grade);
    }
    for (final (ponto, cor) in nos) {
      final trilha = Path()
        ..moveTo(centro.dx, centro.dy)
        ..quadraticBezierTo(
          (ponto.dx + centro.dx) / 2,
          horizonte + 18,
          ponto.dx,
          ponto.dy,
        );
      canvas.drawPath(
        trilha,
        Paint()
          ..style = PaintingStyle.stroke
          ..strokeWidth = 1
          ..color = cor.withValues(alpha: .50),
      );
      _portal(canvas, ponto, math.max(26, escala * .097), cor);
    }
    _portal(canvas, centro, escala * .20, mundo.luz, principal: true);
    for (final ponto in memorias) {
      canvas.drawLine(
        centro,
        ponto,
        Paint()..color = _memoriaCor.withValues(alpha: .44),
      );
      _luzRadial(canvas, ponto, 28, _memoriaCor, .56);
    }
  }

  @override
  bool shouldRepaint(_PinturaTravessia anterior) => true;
}
