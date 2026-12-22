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
  Uint8List? _midiaWeb;
  bool get _pdf => widget.formato == 'application/pdf';
  bool get _audio => widget.formato.startsWith('audio/');

  Future<void> _abrir() async {
    if (_ocupado) return;
    setState(() {
      _ocupado = true;
      _erro = null;
      _midiaWeb = null;
    });
    try {
      final bytes = _pdf
          ? await widget.api.baixarArquivoAutenticado(widget.rota)
          : await widget.api.visualizarMidiaHistoria(
              widget.rota,
              widget.formato,
            );
      if (_pdf &&
          (bytes.length < 5 ||
              bytes.length > 10 * 1024 * 1024 ||
              String.fromCharCodes(bytes.take(5)) != '%PDF-')) {
        throw const ApiFalha('O anexo não é um PDF válido ou excede 10 MB.');
      }
      if (!mounted || !widget.api.autenticado) return;
      if (kIsWeb) {
        setState(() => _midiaWeb = bytes);
        return;
      }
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
      title: Text(
        _pdf
            ? 'Documento da história'
            : (_audio ? 'Áudio da história' : 'Vídeo da história'),
      ),
    ),
    body: ColunaCentral(
      largura: 680,
      children: [
        PainelCosmos(
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              Icon(
                _pdf
                    ? Icons.picture_as_pdf_outlined
                    : (_audio
                          ? Icons.headphones_rounded
                          : Icons.videocam_outlined),
                color: ciano,
              ),
              const SizedBox(height: 12),
              Text(widget.nome, style: Theme.of(context).textTheme.titleLarge),
              const SizedBox(height: 16),
              if (_midiaWeb case final Uint8List bytes)
                ReprodutorWeb(
                  bytes: bytes,
                  formato: widget.formato,
                  nome: widget.nome,
                  falhou: () {
                    if (mounted)
                      setState(() {
                        _midiaWeb = null;
                        _erro = 'O navegador não conseguiu reproduzir este arquivo.';
                      });
                  },
                )
              else
                AcaoPrincipal(
                  _pdf
                      ? 'Abrir PDF'
                      : (_audio ? 'Ouvir áudio' : 'Assistir vídeo'),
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
