part of 'arquivos_realidade.dart';

class _GaleriaHistoria extends StatefulWidget {
  const _GaleriaHistoria({
    required this.api,
    required this.rotaVida,
    required this.rotaAnexos,
    required this.gerenciaAnexos,
  });
  final ParallelMeApi api;
  final String rotaVida;
  final String rotaAnexos;
  final bool gerenciaAnexos;

  @override
  State<_GaleriaHistoria> createState() => _GaleriaHistoriaState();
}

class _GaleriaHistoriaState extends State<_GaleriaHistoria> {
  static const _categorias = {
    '': 'Todos',
    'imagem': 'Imagens',
    'audio': 'Áudios',
    'video': 'Vídeos',
    'documento': 'Documentos',
    'outro': 'Outros',
  };
  String _categoria = '';
  int _versao = 0;

  Future<void> _abrir(Dados arquivo) async {
    final alterou = await Navigator.of(context).push<bool>(
      MaterialPageRoute(
        builder: (_) => _ArquivoDetalhe(
          api: widget.api,
          rotaVida: widget.rotaVida,
          rotaAnexos: widget.gerenciaAnexos ? widget.rotaAnexos : null,
          rotaMidia: widget.rotaAnexos,
          arquivo: arquivo,
        ),
      ),
    );
    if (mounted && alterou == true) setState(() => _versao++);
  }

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(title: const Text('Galeria da história')),
    body: ListaPaginada(
      api: widget.api,
      rota:
          '${widget.rotaAnexos}/midias${_categoria.isEmpty ? '' : '?categoria=$_categoria'}',
      tamanhoPagina: 20,
      versao: _versao,
      vazia: 'Nenhum arquivo nesta categoria.',
      cabecalho: [
        Wrap(
          runSpacing: 8,
          spacing: 8,
          children: [
            for (final categoria in _categorias.entries)
              ChoiceChip(
                label: Text(categoria.value),
                selected: _categoria == categoria.key,
                onSelected: (_) => setState(() => _categoria = categoria.key),
              ),
          ],
        ),
        const SizedBox(height: 12),
      ],
      montar: (arquivos) => Column(
        children: [
          for (final arquivo in arquivos)
            Card(
              child: ListTile(
                leading: Icon(switch ((arquivo['tipoMime'] as String)
                    .split('/')
                    .first) {
                  'image' => Icons.image_outlined,
                  'audio' => Icons.headphones_rounded,
                  'video' => Icons.videocam_outlined,
                  _ => Icons.description_outlined,
                }, color: ciano),
                title: Text(arquivo['nomeOriginal'] as String),
                subtitle: Text(
                  [
                    if (arquivo['capa'] == true) 'Capa',
                    formatarBytes(arquivo['tamanhoBytes'] as num),
                  ].join(' · '),
                ),
                trailing: const Icon(Icons.chevron_right_rounded),
                onTap: () => _abrir(arquivo),
              ),
            ),
        ],
      ),
    ),
  );
}

class _PreviaImagem extends StatefulWidget {
  const _PreviaImagem({
    required this.api,
    required this.rota,
    required this.nome,
  });
  final ParallelMeApi api;
  final String rota;
  final String nome;

  @override
  State<_PreviaImagem> createState() => _PreviaImagemState();
}

class _PreviaImagemState extends State<_PreviaImagem> {
  late var _imagem = widget.api.visualizarImagemHistoria(widget.rota);

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(title: Text(widget.nome, overflow: TextOverflow.ellipsis)),
    body: Leitura(
      futuro: _imagem,
      recarregar: () => setState(
        () => _imagem = widget.api.visualizarImagemHistoria(widget.rota),
      ),
      montar: (bytes) => SizedBox.expand(
        child: InteractiveViewer(
          maxScale: 5,
          child: Center(
            child: Image.memory(
              bytes,
              fit: BoxFit.contain,
              semanticLabel: widget.nome,
              errorBuilder: (context, erro, pilha) => const Padding(
                padding: EdgeInsets.all(20),
                child: Aviso(
                  'Não foi possível abrir a imagem. Volte ao detalhe para baixar o arquivo.',
                  erro: true,
                ),
              ),
            ),
          ),
        ),
      ),
    ),
  );
}
