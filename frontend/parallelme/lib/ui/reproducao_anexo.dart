part of 'arquivos_realidade.dart';

const _canalReproducao = MethodChannel('parallelme/reproducao');
bool get _reproducaoNativaDisponivel =>
    !kIsWeb &&
    (defaultTargetPlatform == TargetPlatform.android ||
        defaultTargetPlatform == TargetPlatform.iOS);

class _ReproducaoAnexo extends StatefulWidget {
  const _ReproducaoAnexo({
    required this.api,
    required this.rota,
    required this.nome,
    required this.formato,
  });

  final ParallelMeApi api;
  final String rota;
  final String nome;
  final String formato;

  @override
  State<_ReproducaoAnexo> createState() => _ReproducaoAnexoState();
}

class _ReproducaoAnexoState extends State<_ReproducaoAnexo> {
  bool _ocupado = false;
  String? _erro;
  bool get _audio => widget.formato.startsWith('audio/');

  Future<void> _abrir() async {
    if (_ocupado) return;
    setState(() {
      _ocupado = true;
      _erro = null;
    });
    try {
      final bytes = await widget.api.visualizarMidiaHistoria(
        widget.rota,
        widget.formato,
      );
      if (!mounted || !widget.api.autenticado) return;
      await _canalReproducao.invokeMethod<void>('abrir', {
        'bytes': bytes,
        'formato': widget.formato,
        'nome': widget.nome,
      });
    } on PlatformException {
      if (mounted)
        setState(
          () => _erro = 'O dispositivo não conseguiu abrir este arquivo.',
        );
    } on MissingPluginException {
      if (mounted)
        setState(
          () => _erro = 'A reprodução não está disponível neste aplicativo.',
        );
    } catch (erro) {
      if (mounted) setState(() => _erro = erroVisivel(erro));
    } finally {
      if (mounted) setState(() => _ocupado = false);
    }
  }

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(
      title: Text(_audio ? 'Áudio da história' : 'Vídeo da história'),
    ),
    body: ColunaCentral(
      largura: 680,
      children: [
        PainelCosmos(
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              Icon(
                _audio ? Icons.headphones_rounded : Icons.videocam_outlined,
                color: ciano,
              ),
              const SizedBox(height: 12),
              Text(widget.nome, style: Theme.of(context).textTheme.titleLarge),
              const SizedBox(height: 16),
              AcaoPrincipal(
                _audio ? 'Ouvir áudio' : 'Assistir vídeo',
                ocupado: _ocupado,
                acao: _abrir,
              ),
            ],
          ),
        ),
        if (_erro case final String erro) Aviso(erro, erro: true),
      ],
    ),
  );
}
