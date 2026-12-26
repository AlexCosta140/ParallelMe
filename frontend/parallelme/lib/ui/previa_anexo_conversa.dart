part of 'conversa_sala.dart';

class _PreviaAnexoConversa extends StatefulWidget {
  const _PreviaAnexoConversa({
    required this.api,
    required this.rota,
    required this.nome,
  });

  final ParallelMeApi api;
  final String rota;
  final String nome;

  @override
  State<_PreviaAnexoConversa> createState() => _PreviaAnexoConversaState();
}

class _PreviaAnexoConversaState extends State<_PreviaAnexoConversa> {
  late Future<Uint8List> _dados = _carregar();
  bool _abrindo = false;
  String? _erro;

  Future<Uint8List> _carregar() => widget.api.baixarArquivoAutenticado(widget.rota);

  Future<void> _abrirPdf(Uint8List bytes) async {
    if (_abrindo) return;
    setState(() {
      _abrindo = true;
      _erro = null;
    });
    try {
      await abrirArquivoNativo(bytes, 'application/pdf', widget.nome);
    } catch (erro) {
      if (mounted) setState(() => _erro = erroVisivel(erro));
    } finally {
      if (mounted) setState(() => _abrindo = false);
    }
  }

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(title: const Text('Visualizar anexo')),
    body: Leitura(
      futuro: _dados,
      recarregar: () => setState(() => _dados = _carregar()),
      montar: (bytes) => ColunaCentral(
        largura: 760,
        children: [
          Text(widget.nome, style: Theme.of(context).textTheme.titleLarge),
          const SizedBox(height: 12),
          if (widget.nome.endsWith('.pdf'))
            FilledButton.icon(
              onPressed: _abrindo ? null : () => _abrirPdf(bytes),
              icon: const Icon(Icons.picture_as_pdf_outlined),
              label: Text(_abrindo ? 'Abrindo…' : 'Abrir PDF'),
            )
          else
            ConstrainedBox(
              constraints: const BoxConstraints(maxHeight: 540),
              child: Image.memory(
                bytes,
                fit: BoxFit.contain,
                cacheWidth: 1200,
                cacheHeight: 1200,
                semanticLabel: 'Prévia da imagem anexada',
                errorBuilder: (_, _, _) =>
                    const Aviso('Não foi possível exibir esta imagem.', erro: true),
              ),
            ),
          if (_erro case final String erro) Aviso(erro, erro: true),
        ],
      ),
    ),
  );
}
