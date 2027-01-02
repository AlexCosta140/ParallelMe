import 'package:flutter/material.dart';

import '../api/parallelme_api.dart';
import 'conversa_sala.dart';
import 'cosmos.dart';
import 'preferencias_visuais.dart';
import 'decisoes_ui.dart';
import 'fuso_conta.dart';
import 'registros_vida.dart';

part 'pesquisa_historico_vida.dart';

enum _TipoPesquisa {
  historias('Histórias', 'historias', Icons.auto_stories_outlined),
  memorias('Memórias', 'memorias', Icons.psychology_alt_outlined),
  conversas('Conversas', 'historias', Icons.forum_outlined);

  const _TipoPesquisa(this.nomeTela, this.moduloCategoria, this.icone);
  final String nomeTela;
  final String moduloCategoria;
  final IconData icone;
}

class PesquisaVidaTela extends StatefulWidget {
  const PesquisaVidaTela({
    super.key,
    required this.api,
    required this.rotaVida,
    required this.vidaNome,
    required this.usuarioId,
    required this.edita,
    required this.inicio,
    this.termoInicial,
    this.recursoInicial,
    this.periodoInicial,
  });

  final ParallelMeApi api;
  final String rotaVida;
  final String vidaNome;
  final String usuarioId;
  final bool edita;
  final Dados inicio;
  final String? termoInicial;
  final String? recursoInicial;
  final DateTimeRange? periodoInicial;

  @override
  State<PesquisaVidaTela> createState() => _PesquisaVidaTelaState();
}

class _PesquisaVidaTelaState extends State<PesquisaVidaTela> {
  final _form = GlobalKey<FormState>();
  final _termo = TextEditingController();
  _TipoPesquisa _tipo = _TipoPesquisa.historias;
  int _visibilidade = 0;
  DateTime? _de;
  DateTime? _ate;
  Dados? _categoria;
  ({_TipoPesquisa tipo, Map<String, String> parametros})? _consulta;
  int _busca = 0;
  int _versao = 0;
  bool _abrindo = false;
  late bool _modoPergunta = widget.termoInicial == null;
  String? _erro;

  @override
  void initState() {
    super.initState();
    final termo = widget.termoInicial;
    if (termo == null) return;
    _termo.text = termo;
    _tipo = _TipoPesquisa.values.firstWhere(
      (tipo) => tipo.name == widget.recursoInicial,
      orElse: () => _TipoPesquisa.historias,
    );
    _de = widget.periodoInicial?.start;
    _ate = widget.periodoInicial?.end;
    _consulta = (
      tipo: _tipo,
      parametros: {
        'termo': termo,
        if (_de case final DateTime de) 'de': diaIso(de),
        if (_ate case final DateTime ate) 'ate': diaIso(ate),
      },
    );
  }

  @override
  void dispose() {
    _termo.dispose();
    super.dispose();
  }

  void _buscar() {
    if (_abrindo || !_form.currentState!.validate()) return;
    final de = _de;
    final ate = _ate;
    if (de != null && ate != null && de.isAfter(ate)) {
      setState(
        () => _erro = 'A data inicial precisa ser anterior ou igual à final.',
      );
      return;
    }
    FocusScope.of(context).unfocus();
    setState(() {
      _erro = null;
      _busca++;
      _consulta = (
        tipo: _tipo,
        parametros: {
          'termo': _termo.text.trim(),
          if (_visibilidade != 0) 'visibilidade': '$_visibilidade',
          if (_categoria != null)
            'categoria': _categoria!['categoriaId'] as String,
          if (de != null) 'de': diaIso(de),
          if (ate != null) 'ate': diaIso(ate),
        },
      );
    });
  }

  Future<void> _categoriaTela() async {
    final selecionada = await Navigator.of(context).push<Dados>(
      MaterialPageRoute(
        builder: (_) => EscolherCategoriaRegistroTela(
          api: widget.api,
          rota:
              '${widget.rotaVida}/${_tipo.moduloCategoria}/categorias?incluirInativas=true',
        ),
      ),
    );
    if (selecionada != null && mounted)
      setState(() => _categoria = selecionada.isEmpty ? null : selecionada);
  }

  Future<void> _data(bool inicio) async {
    final data = await escolherPrazo(
      context,
      inicio ? _de : _ate,
      ajuda: inicio ? 'Selecione a data inicial' : 'Selecione a data final',
    );
    if (data == null || !mounted) return;
    setState(() {
      if (inicio) {
        _de = data;
      } else {
        _ate = data;
      }
    });
  }

  Future<void> _abrir(Dados item) async {
    final consulta = _consulta;
    if (_abrindo || consulta == null) return;
    setState(() {
      _abrindo = true;
      _erro = null;
    });
    try {
      final id = item['id'] as String;
      if (consulta.tipo == _TipoPesquisa.conversas) {
        final acesso = item['compartilhamentoId'] as String?;
        final rota = rotaComCompartilhamento(
          '${widget.rotaVida}/pesquisa/conversas/$id',
          acesso,
          {'termo': consulta.parametros['termo']!},
        );
        final dados = await widget.api.obter(rota);
        if (!mounted) return;
        final encontrada = dados['mensagemId'] as String?;
        final numero = dados['numeroSequencial'] as int?;
        final conversa = objeto(dados['conversa']);
        await Navigator.of(context).push<void>(
          MaterialPageRoute(
            builder: (_) => ConversaSala(
              api: widget.api,
              rota: '${widget.rotaVida}/conversas/$id',
              item: conversa,
              proprietaria:
                  acesso == null &&
                  conversa['iniciadaPorUsuarioId'] == widget.usuarioId,
              edita: widget.edita,
              vidaNome: widget.vidaNome,
              pontoPesquisa: encontrada == null || numero == null
                  ? null
                  : (mensagemId: encontrada, numeroSequencial: numero),
            ),
          ),
        );
        if (mounted) setState(() => _versao++);
      } else {
        final tipo = consulta.tipo == _TipoPesquisa.historias
            ? TipoRegistro.historia
            : TipoRegistro.memoria;
        final alterou = await _abrirRegistro(tipo, id);
        if (alterou == true && mounted) setState(() => _versao++);
      }
    } catch (erro) {
      if (mounted) setState(() => _erro = erroVisivel(erro));
    } finally {
      if (mounted) setState(() => _abrindo = false);
    }
  }

  Future<bool?> _abrirRegistro(TipoRegistro tipo, String id) {
    final categorias = lista(widget.inicio[tipo.categoriasIniciais] ?? []);
    return Navigator.of(context).push<bool>(
      MaterialPageRoute(
        builder: (_) => RegistroTela(
          api: widget.api,
          tipo: tipo,
          rota: '${widget.rotaVida}/${tipo.rota}/$id',
          edita: widget.edita,
          usuarioId: widget.usuarioId,
          categorias: categorias,
        ),
      ),
    );
  }

  void _selecionarModo(bool pergunta) {
    if (_modoPergunta == pergunta) return;
    FocusScope.of(context).unfocus();
    setState(() => _modoPergunta = pergunta);
  }

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(title: const Text('Pesquisa da realidade')),
    body: Column(
      children: [
        Padding(
          padding: const EdgeInsets.fromLTRB(16, 8, 16, 4),
          child: Wrap(
            alignment: WrapAlignment.center,
            spacing: 8,
            runSpacing: 4,
            children: [
              ChoiceChip(
                label: const Text('Perguntar ao histórico'),
                selected: _modoPergunta,
                onSelected: (_) => _selecionarModo(true),
              ),
              ChoiceChip(
                label: const Text('Palavra-chave'),
                selected: !_modoPergunta,
                onSelected: (_) => _selecionarModo(false),
              ),
            ],
          ),
        ),
        Expanded(
          child: IndexedStack(
            index: _modoPergunta ? 0 : 1,
            sizing: StackFit.expand,
            children: [
              ExcludeFocus(
                excluding: !_modoPergunta,
                child: PrimaryScrollController.none(
                  child: _PesquisaHistoricoVida(
                    api: widget.api,
                    rotaVida: widget.rotaVida,
                    vidaNome: widget.vidaNome,
                    abrir: _abrirRegistro,
                  ),
                ),
              ),
              ExcludeFocus(
                excluding: _modoPergunta,
                child: PrimaryScrollController.none(
                  child: _buscaLiteral(context),
                ),
              ),
            ],
          ),
        ),
      ],
    ),
  );

  Widget _buscaLiteral(BuildContext context) {
    final busca = _consulta;
    final cabecalho = <Widget>[
      _filtros(),
      if (_erro != null) ...[
        const SizedBox(height: 12),
        Aviso(_erro!, erro: true),
      ],
      if (_abrindo) ...[
        const SizedBox(height: 12),
        const LinearProgressIndicator(),
      ],
      const SizedBox(height: 18),
      if (busca != null) ...[
        Text(
          '${busca.tipo.nomeTela} · “${busca.parametros['termo']}”',
          style: Theme.of(context).textTheme.titleLarge,
        ),
        const SizedBox(height: 12),
      ],
    ];
    return busca == null
        ? ColunaCentral(largura: 960, children: cabecalho)
        : ListaPaginada(
            key: ValueKey(_busca),
            api: widget.api,
            versao: _versao,
            rota: Uri.parse('${widget.rotaVida}/pesquisa/${busca.tipo.name}')
                .replace(queryParameters: busca.parametros)
                .toString(),
            vazia: 'Nenhum resultado para este termo e filtros.',
            cabecalho: cabecalho,
            montar: (itens) => Column(
              children: [
                for (final item in itens)
                  Padding(
                    padding: const EdgeInsets.only(bottom: 10),
                    child: Card(
                      child: ListTile(
                        leading: Icon(
                          busca.tipo.icone,
                          color: busca.tipo == _TipoPesquisa.conversas
                              ? violeta
                              : ciano,
                        ),
                        title: Text(_titulo(item, busca.tipo)),
                        subtitle: Text(
                          [
                            if (item['dataReferencia'] case final String dia)
                              prazoFormatado(context, dia),
                            if (item['compartilhamentoId'] != null)
                              'Compartilhada',
                          ].join(' · '),
                        ),
                        trailing: const Icon(Icons.chevron_right_rounded),
                        onTap: _abrindo ? null : () => _abrir(item),
                      ),
                    ),
                  ),
              ],
            ),
          );
  }

  String _titulo(Dados item, _TipoPesquisa tipo) {
    final titulo = item['titulo'] as String?;
    return titulo == null || titulo.trim().isEmpty
        ? tipo == _TipoPesquisa.conversas
              ? 'Conversa sem título'
              : 'Registro sem título'
        : titulo;
  }

  Widget _filtros() => PainelCosmos(
    child: Form(
      key: _form,
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.stretch,
        children: [
          Text(
            widget.vidaNome,
            style: TextStyle(color: Theme.of(context).colorScheme.primary),
          ),
          const SizedBox(height: 10),
          TextFormField(
            controller: _termo,
            maxLength: 120,
            enabled: !_abrindo,
            textInputAction: TextInputAction.search,
            onFieldSubmitted: (_) => _buscar(),
            validator: (valor) => (valor?.trim().length ?? 0) < 2
                ? 'Informe ao menos dois caracteres.'
                : null,
            decoration: const InputDecoration(
              labelText: 'Palavra-chave',
              prefixIcon: Icon(Icons.search_rounded),
            ),
          ),
          const SizedBox(height: 8),
          Wrap(
            spacing: 8,
            runSpacing: 6,
            children: [
              for (final tipo in _TipoPesquisa.values)
                ChoiceChip(
                  avatar: Icon(tipo.icone, size: 18),
                  label: Text(tipo.nomeTela),
                  selected: tipo == _tipo,
                  onSelected: _abrindo
                      ? null
                      : (_) => setState(() {
                          if (tipo.moduloCategoria != _tipo.moduloCategoria)
                            _categoria = null;
                          _tipo = tipo;
                        }),
                ),
            ],
          ),
          const SizedBox(height: 10),
          ExpansionTile(
            key: const PageStorageKey('filtros-pesquisa-vida'),
            title: const Text('Filtros'),
            tilePadding: EdgeInsets.zero,
            expandedCrossAxisAlignment: CrossAxisAlignment.stretch,
            children: [
              DropdownButtonFormField<int>(
                initialValue: _visibilidade,
                decoration: const InputDecoration(labelText: 'Visibilidade'),
                items: const [
                  DropdownMenuItem(
                    value: 0,
                    child: Text('Todas as visibilidades'),
                  ),
                  DropdownMenuItem(value: 1, child: Text('Compartilhada')),
                  DropdownMenuItem(value: 2, child: Text('Privada')),
                ],
                onChanged: _abrindo
                    ? null
                    : (valor) => setState(() => _visibilidade = valor ?? 0),
              ),
              const SizedBox(height: 10),
              ListTile(
                contentPadding: EdgeInsets.zero,
                leading: const Icon(Icons.category_outlined),
                title: Text(
                  _categoria?['nome'] as String? ?? 'Todas as categorias',
                ),
                trailing: const Icon(Icons.chevron_right_rounded),
                onTap: _abrindo ? null : _categoriaTela,
              ),
              _dataFiltro('Data inicial', _de, true),
              _dataFiltro('Data final', _ate, false),
            ],
          ),
          const SizedBox(height: 10),
          Align(
            alignment: Alignment.centerLeft,
            child: FilledButton.icon(
              onPressed: _abrindo ? null : _buscar,
              icon: const Icon(Icons.search_rounded),
              label: const Text('Pesquisar'),
            ),
          ),
        ],
      ),
    ),
  );

  Widget _dataFiltro(String rotulo, DateTime? dia, bool inicio) => ListTile(
    contentPadding: EdgeInsets.zero,
    leading: const Icon(Icons.event_outlined),
    title: Text(rotulo),
    subtitle: dia == null ? null : Text(dataPreferida(context, dia)),
    onTap: _abrindo ? null : () => _data(inicio),
    trailing: dia == null
        ? null
        : IconButton(
            tooltip: 'Limpar ${rotulo.toLowerCase()}',
            icon: const Icon(Icons.close_rounded),
            onPressed: _abrindo
                ? null
                : () => setState(() {
                    if (inicio) {
                      _de = null;
                    } else {
                      _ate = null;
                    }
                  }),
          ),
  );
}
