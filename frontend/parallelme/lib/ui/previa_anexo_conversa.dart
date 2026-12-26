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

class _TextoPdfConversa extends StatefulWidget {
  const _TextoPdfConversa({required this.api, required this.rota});

  final ParallelMeApi api;
  final String rota;

  @override
  State<_TextoPdfConversa> createState() => _TextoPdfConversaState();
}

class _TextoPdfConversaState extends State<_TextoPdfConversa> {
  late Future<Dados> _texto = widget.api.obter(widget.rota);

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(title: const Text('Texto do PDF')),
    body: Leitura(
      futuro: _texto,
      recarregar: () => setState(() => _texto = widget.api.obter(widget.rota)),
      montar: (dados) {
        final texto = dados['texto'] as String;
        return ColunaCentral(
          largura: 760,
          children: [
            Text("${dados['paginasLidas']} de ${dados['totalPaginas']} páginas consultadas"),
            const SizedBox(height: 12),
            if (dados['parcial'] == true)
              const Aviso('A extração mostra somente parte do documento.'),
            if (texto.isEmpty)
              const Aviso('Nenhum texto selecionável foi encontrado nas páginas consultadas.')
            else
              PainelCosmos(child: SelectableText(texto)),
          ],
        );
      },
    ),
  );
}
