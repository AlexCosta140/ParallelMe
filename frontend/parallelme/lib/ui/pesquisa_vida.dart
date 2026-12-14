import 'package:flutter/material.dart';

import '../api/parallelme_api.dart';
import 'conversa_sala.dart';
import 'cosmos.dart';
import 'preferencias_visuais.dart';
import 'decisoes_ui.dart';
import 'registros_vida.dart';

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
  });

  final ParallelMeApi api;
  final String rotaVida;
  final String vidaNome;
  final String usuarioId;
  final bool edita;
  final Dados inicio;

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
  String? _erro;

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
        builder: (_) => _CategoriaPesquisaTela(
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
        final categorias = lista(widget.inicio[tipo.categoriasIniciais] ?? []);
        final alterou = await Navigator.of(context).push<bool>(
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
        if (alterou == true && mounted) setState(() => _versao++);
      }
    } catch (erro) {
      if (mounted) setState(() => _erro = erroVisivel(erro));
    } finally {
      if (mounted) setState(() => _abrindo = false);
    }
  }

  @override
  Widget build(BuildContext context) {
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
    return Scaffold(
      appBar: AppBar(title: const Text('Pesquisa da realidade')),
      body: busca == null
          ? ColunaCentral(largura: 960, children: cabecalho)
          : ListaPaginada(
              key: ValueKey(_busca),
              api: widget.api,
              versao: _versao,
              rota: Uri.parse(
                '${widget.rotaVida}/pesquisa/${busca.tipo.name}',
              ).replace(queryParameters: busca.parametros).toString(),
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

class _CategoriaPesquisaTela extends StatelessWidget {
  const _CategoriaPesquisaTela({required this.api, required this.rota});
  final ParallelMeApi api;
  final String rota;

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(title: const Text('Categoria da pesquisa')),
    body: ListaPaginada(
      api: api,
      rota: rota,
      vazia: 'Nenhuma categoria disponível.',
      cabecalho: [
        Align(
          alignment: Alignment.centerLeft,
          child: OutlinedButton(
            onPressed: () =>
                Navigator.of(context).pop(const <String, dynamic>{}),
            child: const Text('Todas as categorias'),
          ),
        ),
        const SizedBox(height: 12),
      ],
      montar: (itens) => Column(
        children: [
          for (final item in itens)
            Padding(
              padding: const EdgeInsets.only(bottom: 10),
              child: Card(
                child: ListTile(
                  title: Text(item['nome'] as String),
                  subtitle: item['ativa'] == true
                      ? null
                      : const Text('Inativa'),
                  onTap: () => Navigator.of(context).pop(item),
                ),
              ),
            ),
        ],
      ),
    ),
  );
}
