import 'dart:typed_data';

import 'package:file_saver/file_saver.dart';
import 'package:file_selector/file_selector.dart';
import 'package:flutter/foundation.dart';
import 'package:flutter/material.dart';
import 'package:flutter/services.dart';

import '../api/parallelme_api.dart';
import '../api/uuid.dart';
import 'cosmos.dart';
import 'finalizacao_fluxo.dart';
import 'decisoes_ui.dart';
import 'leitor_nativo.dart';
import 'reprodutor_web_indisponivel.dart'
    if (dart.library.js_interop) 'reprodutor_web.dart';

part 'acervo_multiverso.dart';
part 'periodo_arquivos.dart';
part 'galeria_historia.dart';
part 'galeria_arquivos.dart';
part 'reproducao_anexo.dart';

class ArquivosRealidadeTela extends StatefulWidget {
  const ArquivosRealidadeTela({
    super.key,
    required this.api,
    required this.rotaVida,
    this.historiaId,
    this.gerenciaAnexos = false,
    this.nome,
    this.categoria,
    this.periodo,
  });

  final ParallelMeApi api;
  final String rotaVida;
  final String? historiaId;
  final bool gerenciaAnexos;
  final String? nome;
  final String? categoria;
  final DateTimeRange? periodo;

  @override
  State<ArquivosRealidadeTela> createState() => _ArquivosRealidadeTelaState();
}

class _ArquivosRealidadeTelaState extends State<ArquivosRealidadeTela> {
  int _versao = 0;
  bool _grade = true;
  late String _nome = widget.nome?.trim() ?? '';
  late _CategoriaAcervo _formato = _CategoriaAcervo.values.firstWhere(
    (formato) => formato.name == widget.categoria,
    orElse: () => _CategoriaAcervo.todas,
  );
  late DateTimeRange? _periodo = widget.periodo;
  String _categoriaHistoria = '';
  late Future<List<Dados>> _categorias = _carregarCategorias();

  Future<List<Dados>> _carregarCategorias() =>
      widget.api.listar('${widget.rotaVida}/arquivos/categorias');

  bool get _filtrado =>
      _nome.isNotEmpty ||
      _formato != _CategoriaAcervo.todas ||
      _periodo != null ||
      _categoriaHistoria.isNotEmpty;

  void _limpar() => setState(() {
    _nome = '';
    _formato = _CategoriaAcervo.todas;
    _periodo = null;
    _categoriaHistoria = '';
  });

  void _atualizar() => setState(() {
    _versao++;
    if (widget.historiaId == null) _categorias = _carregarCategorias();
  });

  Future<void> _filtrarPeriodo() async {
    final periodo = await Navigator.of(context).push<DateTimeRange>(
      MaterialPageRoute(
        builder: (_) => _PeriodoArquivosTela(periodo: _periodo),
      ),
    );
    if (!mounted || periodo == null) return;
    setState(() => _periodo = periodo);
  }

  Future<void> _abrir(Widget tela) async {
    await Navigator.of(context)
        .push<bool>(MaterialPageRoute(builder: (_) => tela));
    if (mounted) _atualizar();
  }

  @override
  Widget build(BuildContext context) {
    final historia = widget.historiaId;
    final rotaHistoria = historia != null
        ? '${widget.rotaVida}/historias/$historia/anexos'
        : null;
    final anexos = widget.gerenciaAnexos ? rotaHistoria : null;
    return Scaffold(
      appBar: AppBar(
        title: Text(
          historia == null ? 'Arquivos da realidade' : 'Arquivos da história',
        ),
        actions: [
          IconButton(
            tooltip: _grade ? 'Ver como lista' : 'Ver como galeria',
            icon: Icon(
              _grade ? Icons.view_list_outlined : Icons.grid_view_rounded,
            ),
            onPressed: () => setState(() => _grade = !_grade),
          ),
          if (rotaHistoria != null)
            IconButton(
              tooltip: 'Galeria da história',
              onPressed: () => _abrir(
                _GaleriaHistoria(
                  api: widget.api,
                  rotaVida: widget.rotaVida,
                  rotaAnexos: rotaHistoria,
                  gerenciaAnexos: widget.gerenciaAnexos,
                ),
              ),
              icon: const Icon(Icons.collections_outlined),
            ),
          if (anexos != null)
            IconButton(
              tooltip: 'Lixeira de anexos',
              onPressed: () =>
                  _abrir(_LixeiraAnexos(api: widget.api, rota: anexos)),
              icon: const Icon(Icons.delete_outline_rounded),
            ),
          if (anexos != null)
            IconButton(
              tooltip: 'Enviar anexo',
              onPressed: () =>
                  _abrir(_EnviarAnexo(api: widget.api, rota: anexos)),
              icon: const Icon(Icons.upload_file_rounded),
            ),
          IconButton(
            tooltip: 'Atualizar arquivos',
            onPressed: _atualizar,
            icon: const Icon(Icons.refresh_rounded),
          ),
        ],
      ),
      body: ListaPaginada(
        api: widget.api,
        rota: Uri(
          path: '${widget.rotaVida}/arquivos',
          queryParameters: {
            ..._parametrosPeriodoArquivos(_periodo),
            if (historia != null) 'historiaId': historia,
            if (_nome.isNotEmpty) 'nome': _nome,
            if (_formato != _CategoriaAcervo.todas) 'categoria': _formato.name,
            if (_categoriaHistoria == _semCategoriaHistoria)
              'semCategoria': 'true'
            else if (_categoriaHistoria.isNotEmpty)
              'categoriaHistoriaId': _categoriaHistoria,
          },
        ).toString(),
        versao: _versao,
        tamanhoPagina: 20,
        vazia: _filtrado
            ? 'Nenhum arquivo corresponde aos filtros.'
            : 'Nenhum arquivo disponível.',
        cabecalho: [
          _FiltrosGaleria(
            formato: _formato,
            categorias: historia == null ? _categorias : null,
            categoriaHistoria: _categoriaHistoria,
            periodo: _periodo,
            nome: _nome,
            filtrarPeriodo: _filtrarPeriodo,
            limpar: _filtrado ? _limpar : null,
            trocarFormato: (formato) => setState(() => _formato = formato),
            trocarCategoria: (categoria) =>
                setState(() => _categoriaHistoria = categoria),
            removerPeriodo: () => setState(() => _periodo = null),
            removerNome: () => setState(() => _nome = ''),
          ),
          const SizedBox(height: 12),
        ],
        montar: (arquivos) => _GaleriaArquivos(
          arquivos: arquivos,
          grade: _grade,
          mostrarHistoria: historia == null,
          abrir: (arquivo) => _abrir(
            _ArquivoDetalhe(
              api: widget.api,
              rotaVida: widget.rotaVida,
              arquivo: arquivo,
              rotaAnexos: anexos,
            ),
          ),
        ),
      ),
    );
  }
}

class _ArquivoDetalhe extends StatefulWidget {
  const _ArquivoDetalhe({
    required this.api,
    required this.rotaVida,
    required this.arquivo,
    this.rotaAnexos,
    this.rotaMidia,
  });
  final ParallelMeApi api;
  final String rotaVida;
  final Dados arquivo;
  final String? rotaAnexos;
  final String? rotaMidia;

  @override
  State<_ArquivoDetalhe> createState() => _ArquivoDetalheState();
}

class _ArquivoDetalheState extends State<_ArquivoDetalhe> {
  bool _ocupado = false;
  String? _erro;

  Future<void> _baixar() async {
    if (_ocupado) return;
    setState(() {
      _ocupado = true;
      _erro = null;
    });
    try {
      final arquivo = widget.arquivo;
      final bytes = await widget.api.baixarArquivoVida(
        widget.rotaVida,
        arquivo['arquivoId'] as String,
      );
      if (!mounted) return;
      final nomeLimpo = (arquivo['nomeOriginal'] as String)
          .replaceAll(RegExp(r'[<>:"/\\|?*\x00-\x1F\x7F]'), '_')
          .replaceAll(RegExp(r'[. ]+$'), '')
          .trim();
      final nomeSeguro = nomeLimpo.isEmpty ? 'arquivo' : nomeLimpo;
      final ponto = nomeSeguro.lastIndexOf('.');
      final nome = ponto > 0 ? nomeSeguro.substring(0, ponto) : nomeSeguro;
      final extensao = ponto > 0 ? nomeSeguro.substring(ponto + 1) : '';
      final destino = kIsWeb
          ? await FileSaver.instance.saveFile(
              name: nome,
              bytes: bytes,
              fileExtension: extensao,
              mimeType: MimeType.other,
            )
          : await FileSaver.instance.saveAs(
              name: nome,
              bytes: bytes,
              fileExtension: extensao,
              mimeType: MimeType.other,
            );
      if (mounted && destino != null && destino.isNotEmpty) {
        ScaffoldMessenger.of(context).showSnackBar(
          SnackBar(
            content: Text(kIsWeb ? 'Download iniciado.' : 'Arquivo salvo.'),
          ),
        );
      }
    } catch (erro) {
      if (mounted) setState(() => _erro = erroVisivel(erro));
    } finally {
      if (mounted) setState(() => _ocupado = false);
    }
  }

  String get _raizMidia =>
      widget.rotaMidia ??
      widget.rotaAnexos ??
      "${widget.rotaVida}/historias/${widget.arquivo['historiaId']}/anexos";

  void _visualizar() {
    final arquivo = widget.arquivo;
    final raiz = _raizMidia;
    final rota = "$raiz/${arquivo['arquivoId']}/visualizacao";
    Navigator.of(context).push<void>(
      MaterialPageRoute(
        builder: (_) => _PreviaImagem(
          api: widget.api,
          rota: rota,
          nome: arquivo['nomeOriginal'] as String,
        ),
      ),
    );
  }

  void _reproduzir(String formato) {
    final arquivo = widget.arquivo;
    Navigator.of(context).push<void>(
      MaterialPageRoute(
        builder: (_) => _ReproducaoAnexo(
          api: widget.api,
          rota: "$_raizMidia/${arquivo['arquivoId']}/visualizacao",
          nome: arquivo['nomeOriginal'] as String,
          formato: formato,
        ),
      ),
    );
  }

  Future<void> _excluir() async {
    final rota = widget.rotaAnexos;
    if (rota == null ||
        _ocupado ||
        !await revisarAcao(
          context,
          titulo: 'Revisar retirada do arquivo',
          item: widget.arquivo['nomeOriginal'] as String,
          efeito: 'O arquivo deixará de aparecer na história e poderá ser restaurado durante o prazo de recuperação.',
          confirmar: 'Mover para lixeira',
          icone: Icons.delete_outline,
        ) ||
        !mounted ||
        _ocupado)
      return;
    setState(() {
      _ocupado = true;
      _erro = null;
    });
    try {
      await widget.api.excluir("$rota/${widget.arquivo['arquivoId']}");
      if (mounted) Navigator.of(context).pop(true);
    } catch (erro) {
      if (mounted) setState(() => _erro = erroVisivel(erro));
    } finally {
      if (mounted) setState(() => _ocupado = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    final arquivo = widget.arquivo;
    return Scaffold(
      appBar: AppBar(title: const Text('Detalhe do arquivo')),
      body: ColunaCentral(
        largura: 760,
        children: [
          PainelCosmos(
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                SelectableText(
                  arquivo['nomeOriginal'] as String,
                  style: Theme.of(context).textTheme.headlineSmall,
                ),
                const SizedBox(height: 12),
                if (arquivo['historia'] case final String historia)
                  Text('História · $historia'),
                Text(
                  arquivo['capa'] == true
                      ? 'Capa da história'
                      : 'Anexo da história',
                ),
                Text(
                  "Tamanho · ${formatarBytes(arquivo['tamanhoBytes'] as num)}",
                ),
                Text("Formato · ${arquivo['tipoMime']}"),
                if (arquivo['nomeCategoriaHistoria']
                    case final String categoria)
                  Text('Categoria da história · $categoria'),
                Text(
                  "Enviado em ${horarioFormatado(context, arquivo['dataUpload'] as String)}",
                ),
                const SizedBox(height: 12),
                if (ParallelMeApi.formatosPreviaImagem.contains(
                      arquivo['tipoMime'],
                    ) &&
                    arquivo['visualizavel'] != false)
                  OutlinedButton.icon(
                    onPressed: _ocupado ? null : _visualizar,
                    icon: const Icon(Icons.visibility_outlined),
                    label: const Text('Visualizar imagem'),
                  ),
                if ((kIsWeb || reproducaoNativaDisponivel) &&
                    arquivo['visualizavel'] != false &&
                    (widget.rotaMidia != null ||
                        widget.rotaAnexos != null ||
                        arquivo['historiaId'] is String))
                  if (arquivo['tipoMime'] case final String formato
                      when ParallelMeApi.formatosPreviaMidia.contains(formato))
                    OutlinedButton.icon(
                      onPressed: _ocupado ? null : () => _reproduzir(formato),
                      icon: const Icon(Icons.play_circle_outline_rounded),
                      label: Text(
                        formato.startsWith('audio/')
                            ? 'Reproduzir áudio'
                            : 'Reproduzir vídeo',
                      ),
                    ),
                if (reproducaoNativaDisponivel &&
                    arquivo['tipoMime'] == 'application/pdf')
                  OutlinedButton.icon(
                    onPressed: _ocupado
                        ? null
                        : () => Navigator.of(context).push<void>(
                            MaterialPageRoute(
                              builder: (_) => _ReproducaoAnexo(
                                api: widget.api,
                                rota:
                                    "${widget.rotaVida}/arquivos/${Uri.encodeComponent(arquivo['arquivoId'] as String)}",
                                nome: arquivo['nomeOriginal'] as String,
                                formato: 'application/pdf',
                              ),
                            ),
                          ),
                    icon: const Icon(Icons.picture_as_pdf_outlined),
                    label: const Text('Visualizar PDF'),
                  ),
                if (widget.rotaMidia != null ||
                    widget.rotaAnexos != null ||
                    arquivo['historiaId'] is String)
                  TextButton.icon(
                    onPressed: _ocupado
                        ? null
                        : () => Navigator.of(context).push<void>(
                            MaterialPageRoute(
                              builder: (_) => _MetadadosAnexo(
                                api: widget.api,
                                rota:
                                    "$_raizMidia/${arquivo['arquivoId']}/metadados",
                              ),
                            ),
                          ),
                    icon: const Icon(Icons.info_outline_rounded),
                    label: const Text('Consultar dados técnicos'),
                  ),
                FilledButton.icon(
                  onPressed: _ocupado ? null : _baixar,
                  icon: const Icon(Icons.download_rounded),
                  label: Text(_ocupado ? 'Aguarde…' : 'Baixar arquivo'),
                ),
                if (widget.rotaAnexos != null)
                  TextButton.icon(
                    onPressed: _ocupado ? null : _excluir,
                    icon: const Icon(Icons.delete_outline_rounded),
                    label: const Text('Mover para lixeira'),
                  ),
              ],
            ),
          ),
          if (_ocupado) const LinearProgressIndicator(),
          if (_erro != null) Aviso(_erro!, erro: true),
        ],
      ),
    );
  }
}

class _EnviarAnexo extends StatefulWidget {
  const _EnviarAnexo({required this.api, required this.rota});
  final ParallelMeApi api;
  final String rota;

  @override
  State<_EnviarAnexo> createState() => _EnviarAnexoState();
}

class _EnviarAnexoState extends State<_EnviarAnexo> {
  late Future<Dados> _formatos = _carregar();
  XFile? _arquivo;
  late String _id;
  bool _ocupado = false;
  String? _erro;

  Future<Dados> _carregar() =>
      widget.api.obter('api/comercial/armazenamento/formatos-anexos');

  Future<void> _executar(Future<void> Function() acao) async {
    if (_ocupado) return;
    setState(() {
      _ocupado = true;
      _erro = null;
    });
    try {
      await acao();
    } catch (erro) {
      if (mounted) {
        setState(
          () => _erro =
              erro is ApiFalha &&
                  erro.codigo == 'ARMAZENAMENTO_COTA_INSUFICIENTE'
              ? 'Não há espaço disponível para enviar este anexo.'
              : erroVisivel(erro),
        );
      }
    } finally {
      if (mounted) setState(() => _ocupado = false);
    }
  }

  Future<void> _selecionar(int limite) => _executar(() async {
    final arquivo = await openFile();
    if (arquivo == null || !mounted) return;
    final tamanho = await arquivo.length();
    if (tamanho < 1 || tamanho > limite) {
      throw ApiFalha(
        'Escolha um arquivo não vazio de até ${formatarBytes(limite)}.',
      );
    }
    if (mounted)
      setState(() {
        _arquivo = arquivo;
        _id = novoUuid();
      });
  });

  Future<void> _enviar(XFile arquivo, int limite) => _executar(() async {
    final bytes = await arquivo.readAsBytes();
    if (bytes.isEmpty || bytes.length > limite) {
      throw ApiFalha(
        'Escolha um arquivo não vazio de até ${formatarBytes(limite)}.',
      );
    }
    if (!mounted) return;
    final confirmou = await revisarAcao(
      context,
      titulo: 'Revisar anexo da história',
      item: arquivo.name,
      efeito:
          'O arquivo ficará disponível para quem puder acessar esta história.',
      confirmar: 'Enviar anexo',
      icone: Icons.upload_file_outlined,
      dados: [('Tamanho', formatarBytes(bytes.length))],
    );
    if (!confirmou || !mounted) return;
    await widget.api.enviarAnexoHistoria(
      '${widget.rota}/$_id',
      bytes,
      arquivo.name,
    );
    if (!mounted) return;
    await mostrarFinalizacaoFluxo(
      context,
      titulo: 'Envio do anexo registrado',
      resumo: 'Consulte os arquivos da história para acompanhar a disponibilidade do anexo.',
      voltar: 'Ver arquivos da história',
      detalhes: [
        ('Arquivo', arquivo.name),
        ('Tamanho', formatarBytes(bytes.length)),
      ],
    );
    if (mounted) Navigator.of(context).pop(true);
  });

  @override
  Widget build(BuildContext context) => PopScope(
    canPop: !_ocupado,
    child: Scaffold(
      appBar: AppBar(title: const Text('Enviar anexo')),
      body: Leitura(
        futuro: _formatos,
        recarregar: () => setState(() => _formatos = _carregar()),
        montar: (formatos) {
          final limite = formatos['limiteBytes'] as int;
          final arquivo = _arquivo;
          return ColunaCentral(
            largura: 740,
            children: [
              PainelCosmos(
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    Text('Tamanho máximo · ${formatarBytes(limite)}'),
                    TextButton.icon(
                      onPressed: _ocupado
                          ? null
                          : () => Navigator.of(context).push<void>(
                              MaterialPageRoute(
                                builder: (_) => _FormatosAnexo(dados: formatos),
                              ),
                            ),
                      icon: const Icon(Icons.description_outlined),
                      label: const Text('Consultar formatos reconhecidos'),
                    ),
                    if (arquivo != null) SelectableText(arquivo.name),
                    const SizedBox(height: 12),
                    Wrap(
                      spacing: 8,
                      runSpacing: 8,
                      children: [
                        OutlinedButton(
                          onPressed: _ocupado
                              ? null
                              : () => _selecionar(limite),
                          child: Text(
                            arquivo == null
                                ? 'Escolher arquivo'
                                : 'Trocar arquivo',
                          ),
                        ),
                        FilledButton(
                          onPressed: _ocupado || arquivo == null
                              ? null
                              : () => _enviar(arquivo, limite),
                          child: const Text('Enviar'),
                        ),
                      ],
                    ),
                  ],
                ),
              ),
              if (_ocupado) const LinearProgressIndicator(),
              if (_erro != null) Aviso(_erro!, erro: true),
            ],
          );
        },
      ),
    ),
  );
}

class _LixeiraAnexos extends StatefulWidget {
  const _LixeiraAnexos({required this.api, required this.rota});
  final ParallelMeApi api;
  final String rota;

  @override
  State<_LixeiraAnexos> createState() => _LixeiraAnexosState();
}

class _LixeiraAnexosState extends State<_LixeiraAnexos> {
  int _versao = 0;

  Future<void> _abrir(Dados item) async {
    final restaurou = await Navigator.of(context).push<bool>(
      MaterialPageRoute(
        builder: (_) =>
            _RecuperarAnexoTela(api: widget.api, rota: widget.rota, item: item),
      ),
    );
    if (restaurou == true && mounted) setState(() => _versao++);
  }

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(title: const Text('Lixeira de anexos')),
    body: ListaPaginada(
      api: widget.api,
      rota: '${widget.rota}/lixeira',
      versao: _versao,
      tamanhoPagina: 20,
      vazia: 'Nenhum anexo disponível para restauração.',
      montar: (arquivos) => Column(
        children: [
          for (final item in arquivos)
            Card(
              child: ListTile(
                title: Text(item['nomeOriginal'] as String),
                subtitle: Text(
                  "Recuperável até ${horarioFormatado(context, item['dataLimiteRestauracao'] as String)}",
                ),
                trailing: const Icon(Icons.chevron_right_rounded),
                onTap: () => _abrir(item),
              ),
            ),
        ],
      ),
    ),
  );
}

class _RecuperarAnexoTela extends StatefulWidget {
  const _RecuperarAnexoTela({
    required this.api,
    required this.rota,
    required this.item,
  });

  final ParallelMeApi api;
  final String rota;
  final Dados item;

  @override
  State<_RecuperarAnexoTela> createState() => _RecuperarAnexoTelaState();
}

class _RecuperarAnexoTelaState extends State<_RecuperarAnexoTela> {
  bool _ocupado = false;
  String? _erro;

  Future<void> _restaurar() async {
    if (_ocupado) return;
    final confirmou = await revisarAcao(
      context,
      titulo: 'Revisar restauração de anexo',
      item: widget.item['nomeOriginal'] as String,
      efeito: 'O arquivo será vinculado novamente à história de origem.',
      confirmar: 'Restaurar anexo',
      icone: Icons.restore_from_trash_outlined,
    );
    if (!confirmou || !mounted || _ocupado) return;
    setState(() {
      _ocupado = true;
      _erro = null;
    });
    try {
      await widget.api.gravar(
        'PUT',
        '${widget.rota}/lixeira/${widget.item['arquivoId']}',
        {},
      );
      if (!mounted) return;
      ScaffoldMessenger.of(context)
          .showSnackBar(const SnackBar(content: Text('Anexo restaurado.')));
      Navigator.of(context).pop(true);
    } catch (erro) {
      if (mounted)
        setState(() {
          _ocupado = false;
          _erro = erroVisivel(erro);
        });
    }
  }

  @override
  Widget build(BuildContext context) {
    final item = widget.item;
    return PopScope(
      canPop: !_ocupado,
      child: Scaffold(
        appBar: AppBar(title: const Text('Recuperar anexo')),
        body: ColunaCentral(
          largura: 680,
          children: [
            PainelCosmos(
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: [
                  Text(
                    item['nomeOriginal'] as String,
                    style: Theme.of(context).textTheme.titleLarge,
                  ),
                  const SizedBox(height: 8),
                  Text(formatarBytes(item['tamanhoBytes'] as num)),
                  Text(
                    'Excluído em ${horarioFormatado(context, item['dataExclusao'] as String)}',
                  ),
                  Text(
                    'Recuperável até ${horarioFormatado(context, item['dataLimiteRestauracao'] as String)}',
                  ),
                ],
              ),
            ),
            if (_erro case final String erro) ...[
              const SizedBox(height: 12),
              Aviso(erro, erro: true),
            ],
            const SizedBox(height: 12),
            AcaoPrincipal(
              'Restaurar anexo',
              ocupado: _ocupado,
              acao: _restaurar,
            ),
          ],
        ),
      ),
    );
  }
}

class _MetadadosAnexo extends StatefulWidget {
  const _MetadadosAnexo({required this.api, required this.rota});
  final ParallelMeApi api;
  final String rota;

  @override
  State<_MetadadosAnexo> createState() => _MetadadosAnexoState();
}

class _MetadadosAnexoState extends State<_MetadadosAnexo> {
  late Future<Dados> _dados = widget.api.obter(widget.rota);

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(title: const Text('Dados técnicos do anexo')),
    body: Leitura(
      futuro: _dados,
      recarregar: () => setState(() => _dados = widget.api.obter(widget.rota)),
      montar: (arquivo) => ColunaCentral(
        largura: 680,
        children: [
          PainelCosmos(
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                SelectableText(
                  arquivo['nomeOriginal'] as String,
                  style: Theme.of(context).textTheme.titleLarge,
                ),
                const SizedBox(height: 12),
                SelectableText('Identificador · ${arquivo['arquivoId']}'),
                SelectableText('Tipo MIME · ${arquivo['tipoMime']}'),
                SelectableText(
                  'Tamanho · ${formatarBytes(arquivo['tamanhoBytes'] as num)}',
                ),
                Text(
                  'Enviado em ${horarioFormatado(context, arquivo['dataUpload'] as String)}',
                ),
              ],
            ),
          ),
        ],
      ),
    ),
  );
}

class _FormatosAnexo extends StatelessWidget {
  const _FormatosAnexo({required this.dados});
  final Dados dados;

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(title: const Text('Formatos de anexo reconhecidos')),
    body: ColunaCentral(
      largura: 700,
      children: [
        Text(
          'Limite por arquivo · ${formatarBytes(dados['limiteBytes'] as num)}',
        ),
        const SizedBox(height: 12),
        for (final formato in lista(dados['reconhecidos']))
          Card(
            child: ListTile(
              title: Text(formato['tipoMime'] as String),
              subtitle: Text(switch (formato['categoria']) {
                'imagem' => 'Imagem',
                'audio' => 'Áudio',
                'video' => 'Vídeo',
                'documento' => 'Documento',
                _ => 'Outro',
              }),
            ),
          ),
      ],
    ),
  );
}
