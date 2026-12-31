import 'package:flutter/material.dart';

import '../api/parallelme_api.dart';
import 'cosmos.dart';
import 'decisoes_ui.dart';
import 'missoes.dart';
import 'editor_vida.dart';
import 'realidade.dart';

part 'realidade_da_alternativa.dart';

class BifurcacoesTela extends StatefulWidget {
  const BifurcacoesTela({
    super.key,
    required this.api,
    required this.vidaId,
    required this.vidaNome,
    required this.edita,
  });

  final ParallelMeApi api;
  final String vidaId;
  final String vidaNome;
  final bool edita;

  @override
  State<BifurcacoesTela> createState() => _BifurcacoesTelaState();
}

class _BifurcacoesTelaState extends State<BifurcacoesTela> {
  String get _rota => 'api/vidas/${widget.vidaId}/bifurcacoes';
  int _versao = 0;

  Future<void> _abrir(String id) async {
    await Navigator.of(context).push<void>(
      MaterialPageRoute(
        builder: (_) => _BifurcacaoTela(
          api: widget.api,
          rota: '$_rota/$id',
          edita: widget.edita,
        ),
      ),
    );
    if (mounted) setState(() => _versao++);
  }

  Future<void> _criar() async {
    final id = await Navigator.of(context).push<String>(
      MaterialPageRoute(
        builder: (_) => EditorDecisaoTela(
          api: widget.api,
          rota: _rota,
          tipo: TipoDecisao.bifurcacao,
        ),
      ),
    );
    if (id != null && mounted) await _abrir(id);
  }

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(title: const Text('Bifurcações')),
    body: ListaPaginada(
      api: widget.api,
      rota: _rota,
      versao: _versao,
      vazia: 'Você ainda não explorou decisões nesta realidade.',
      cabecalho: [
        ClipRRect(
          borderRadius: BorderRadius.circular(24),
          child: Stack(
            children: [
              const Positioned.fill(
                child: ArteOrbital(alinhamento: Alignment(.85, -.14)),
              ),
              const Positioned.fill(
                child: DecoratedBox(
                  decoration: BoxDecoration(
                    gradient: LinearGradient(
                      colors: [Color(0xF1030612), Color(0x68030612)],
                    ),
                  ),
                ),
              ),
              Container(
                width: double.infinity,
                padding: const EdgeInsets.all(26),
                decoration: BoxDecoration(
                  border: Border.all(color: borda),
                  borderRadius: BorderRadius.circular(24),
                ),
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    Text(widget.vidaNome, style: const TextStyle(color: ciano)),
                    const SizedBox(height: 8),
                    Text(
                      'E se eu…?',
                      style: Theme.of(context).textTheme.headlineMedium
                          ?.copyWith(color: const Color(0xFFEEF4FF)),
                    ),
                    const SizedBox(height: 8),
                    const Text(
                      'Registre uma decisão e compare seus desdobramentos.',
                      style: TextStyle(color: Color(0xFFEEF4FF)),
                    ),
                    if (widget.edita) ...[
                      const SizedBox(height: 18),
                      FilledButton.icon(
                        onPressed: _criar,
                        icon: const Icon(Icons.add_rounded),
                        label: const Text('Nova bifurcação'),
                      ),
                    ],
                  ],
                ),
              ),
            ],
          ),
        ),
        const SizedBox(height: 20),
      ],
      montar: (itens) => Column(
        children: [
          for (final item in itens)
            Padding(
              padding: const EdgeInsets.only(bottom: 12),
              child: Card(
                child: ListTile(
                  leading: const Icon(Icons.alt_route_rounded, color: violeta),
                  title: Text(item['titulo'] as String),
                  subtitle: Text(
                    item['decisao'] as String,
                    maxLines: 2,
                    overflow: TextOverflow.ellipsis,
                  ),
                  trailing: const Icon(Icons.chevron_right_rounded),
                  onTap: () => _abrir(item['bifurcacaoId'] as String),
                ),
              ),
            ),
        ],
      ),
    ),
  );
}

class _BifurcacaoTela extends StatefulWidget {
  const _BifurcacaoTela({
    required this.api,
    required this.rota,
    required this.edita,
  });
  final ParallelMeApi api;
  final String rota;
  final bool edita;

  @override
  State<_BifurcacaoTela> createState() => _BifurcacaoTelaState();
}

class _BifurcacaoTelaState extends State<_BifurcacaoTela> {
  late Future<Dados> _dados = widget.api.obter(widget.rota);
  final _selecionadas = <String, Dados>{};
  int _versao = 0;
  bool _ocupada = false;
  String? _erro;

  void _recarregar() => setState(() {
    _dados = widget.api.obter(widget.rota);
    _selecionadas.clear();
    _versao++;
  });

  Future<void> _editar(Dados dados) async {
    final id = await Navigator.of(context).push<String>(
      MaterialPageRoute(
        builder: (_) => EditorDecisaoTela(
          api: widget.api,
          rota: widget.rota,
          tipo: TipoDecisao.bifurcacao,
          atual: dados,
        ),
      ),
    );
    if (id != null && mounted) _recarregar();
  }

  Future<void> _abrirAlternativa(String id) async {
    await Navigator.of(context).push<void>(
      MaterialPageRoute(
        builder: (_) => _AlternativaTela(
          api: widget.api,
          rota: '${widget.rota}/alternativas/$id',
          edita: widget.edita,
        ),
      ),
    );
    if (mounted)
      setState(() {
        _selecionadas.clear();
        _versao++;
      });
  }

  Future<void> _novaAlternativa() async {
    final id = await Navigator.of(context).push<String>(
      MaterialPageRoute(
        builder: (_) => EditorDecisaoTela(
          api: widget.api,
          rota: '${widget.rota}/alternativas',
          tipo: TipoDecisao.alternativa,
        ),
      ),
    );
    if (id != null && mounted) await _abrirAlternativa(id);
  }

  Future<void> _excluir(Dados dados) async {
    if (_ocupada) return;
    if (!await revisarAcao(
          context,
          titulo: 'Excluir bifurcação',
          item: dados['titulo'] as String,
          efeito: 'A decisão e suas alternativas serão removidas. '
              'A API impede a exclusão quando há uma missão vinculada.',
          confirmar: 'Excluir bifurcação',
          icone: Icons.alt_route_rounded,
          dados: [
            ('Decisão registrada', dados['decisao'] as String),
            if (dados['dataCriacao'] case final String data)
              ('Criada em', horarioFormatado(context, data)),
          ],
        ) ||
        !mounted ||
        _ocupada)
      return;
    setState(() {
      _ocupada = true;
      _erro = null;
    });
    try {
      await widget.api.excluir(
        widget.rota,
        versao: dados['versaoRegistro'] as String,
      );
      if (mounted) Navigator.of(context).pop();
    } catch (erro) {
      if (mounted)
        setState(() {
          _ocupada = false;
          _erro = erroVisivel(erro);
        });
    }
  }

  void _alternar(Dados item, bool selecionar) => setState(() {
    final id = item['alternativaId'] as String;
    if (selecionar && _selecionadas.length < 2) {
      _selecionadas[id] = item;
    } else if (!selecionar) {
      _selecionadas.remove(id);
    }
  });

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(title: const Text('Decisão simulada')),
    body: Leitura(
      futuro: _dados,
      recarregar: _recarregar,
      montar: (dados) => ListaPaginada(
        api: widget.api,
        rota: '${widget.rota}/alternativas',
        versao: _versao,
        vazia: 'Ainda não há alternativas para esta decisão.',
        cabecalho: [
          PainelCosmos(
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                const Icon(Icons.alt_route_rounded, color: violeta, size: 34),
                const SizedBox(height: 12),
                Text(
                  dados['titulo'] as String,
                  style: Theme.of(context).textTheme.headlineMedium,
                ),
                const SizedBox(height: 12),
                SelectableText(dados['decisao'] as String),
                const SizedBox(height: 12),
                Wrap(
                  spacing: 8,
                  runSpacing: 8,
                  children: [
                    TextButton.icon(
                      onPressed: _ocupada
                          ? null
                          : () => _abrirHistorico(
                              context,
                              widget.api,
                              widget.rota,
                              'decisao',
                            ),
                      icon: const Icon(Icons.history_rounded),
                      label: const Text('Histórico'),
                    ),
                    if (widget.edita) ...[
                      TextButton.icon(
                        onPressed: _ocupada ? null : () => _editar(dados),
                        icon: const Icon(Icons.edit_outlined),
                        label: const Text('Editar'),
                      ),
                      TextButton(
                        onPressed: _ocupada ? null : () => _excluir(dados),
                        child: const Text('Excluir'),
                      ),
                    ],
                  ],
                ),
              ],
            ),
          ),
          const SizedBox(height: 16),
          if (_erro != null) ...[
            Aviso(_erro!, erro: true),
            const SizedBox(height: 12),
          ],
          Wrap(
            crossAxisAlignment: WrapCrossAlignment.center,
            spacing: 14,
            runSpacing: 8,
            children: [
              Text(
                'Alternativas',
                style: Theme.of(context).textTheme.titleLarge,
              ),
              if (widget.edita)
                OutlinedButton.icon(
                  onPressed: _ocupada ? null : _novaAlternativa,
                  icon: const Icon(Icons.add_rounded),
                  label: const Text('Nova alternativa'),
                ),
              OutlinedButton(
                onPressed: _selecionadas.length == 2 && !_ocupada
                    ? () => Navigator.of(context).push<void>(
                        MaterialPageRoute(
                          builder: (_) => _CompararTela(
                            itens: _selecionadas.values.toList(),
                          ),
                        ),
                      )
                    : null,
                child: Text('Comparar (${_selecionadas.length}/2)'),
              ),
            ],
          ),
          const SizedBox(height: 12),
        ],
        montar: (itens) => Column(
          children: [
            for (final item in itens)
              Padding(
                padding: const EdgeInsets.only(bottom: 10),
                child: Row(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    const Padding(
                      padding: EdgeInsets.only(top: 20, right: 9),
                      child: Icon(
                        Icons.trip_origin_rounded,
                        color: ciano,
                        size: 16,
                      ),
                    ),
                    Expanded(
                      child: Card(
                        child: Column(
                          children: [
                            ListTile(
                              title: Text(item['titulo'] as String),
                              subtitle: Text(
                                classificacoesNarrativas[item['classificacao']] ??
                                    '',
                              ),
                              trailing: const Icon(Icons.chevron_right_rounded),
                              onTap: _ocupada
                                  ? null
                                  : () => _abrirAlternativa(
                                      item['alternativaId'] as String,
                                    ),
                            ),
                            CheckboxListTile(
                              controlAffinity: ListTileControlAffinity.leading,
                              title: const Text('Selecionar para comparar'),
                              value: _selecionadas.containsKey(
                                item['alternativaId'],
                              ),
                              onChanged:
                                  _ocupada ||
                                      (_selecionadas.length == 2 &&
                                          !_selecionadas.containsKey(
                                            item['alternativaId'],
                                          ))
                                  ? null
                                  : (valor) => _alternar(item, valor == true),
                            ),
                          ],
                        ),
                      ),
                    ),
                  ],
                ),
              ),
          ],
        ),
      ),
    ),
  );
}

class _AlternativaTela extends StatefulWidget {
  const _AlternativaTela({
    required this.api,
    required this.rota,
    required this.edita,
  });
  final ParallelMeApi api;
  final String rota;
  final bool edita;

  @override
  State<_AlternativaTela> createState() => _AlternativaTelaState();
}

class _AlternativaTelaState extends State<_AlternativaTela> {
  late Future<Dados> _dados = widget.api.obter(widget.rota);
  bool _ocupada = false;
  String? _erro;

  void _recarregar() => setState(() => _dados = widget.api.obter(widget.rota));

  Future<void> _editar(Dados dados) async {
    final id = await Navigator.of(context).push<String>(
      MaterialPageRoute(
        builder: (_) => EditorDecisaoTela(
          api: widget.api,
          rota: widget.rota,
          tipo: TipoDecisao.alternativa,
          atual: dados,
        ),
      ),
    );
    if (id != null && mounted) _recarregar();
  }

  Future<void> _excluir(Dados dados) async {
    if (_ocupada) return;
    if (!await revisarAcao(
          context,
          titulo: 'Excluir alternativa',
          item: dados['titulo'] as String,
          efeito: 'A alternativa será removida da bifurcação. '
              'A API impede a exclusão quando há uma missão vinculada.',
          confirmar: 'Excluir alternativa',
          icone: Icons.call_split_rounded,
          dados: [
            ('Consequência', dados['consequencia'] as String),
            if (classificacoesNarrativas[dados['classificacao']] case final String tipo)
              ('Classificação', tipo),
          ],
        ) ||
        !mounted ||
        _ocupada)
      return;
    setState(() {
      _ocupada = true;
      _erro = null;
    });
    try {
      await widget.api.excluir(
        widget.rota,
        versao: dados['versaoRegistro'] as String,
      );
      if (mounted) Navigator.of(context).pop();
    } catch (erro) {
      if (mounted)
        setState(() {
          _ocupada = false;
          _erro = erroVisivel(erro);
        });
    }
  }

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(title: const Text('Alternativa')),
    body: Leitura(
      futuro: _dados,
      recarregar: _recarregar,
      montar: (dados) => ColunaCentral(
        largura: 780,
        children: [
          _AlternativaCartao(dados: dados),
          const SizedBox(height: 14),
          if (_erro != null) ...[
            Aviso(_erro!, erro: true),
            const SizedBox(height: 14),
          ],
          Wrap(
            spacing: 8,
            runSpacing: 8,
            children: [
              FilledButton.icon(
                onPressed: _ocupada
                    ? null
                    : () => criarOuAbrirMissao(
                        context,
                        widget.api,
                        origem: dados,
                      ),
                icon: const Icon(Icons.flag_outlined),
                label: const Text('Transformar em missão'),
              ),
              OutlinedButton.icon(
                onPressed: _ocupada
                    ? null
                    : () => _abrirHistorico(
                        context,
                        widget.api,
                        widget.rota,
                        'consequencia',
                      ),
                icon: const Icon(Icons.history_rounded),
                label: const Text('Histórico'),
              ),
              if (widget.edita)
                OutlinedButton.icon(
                  onPressed: _ocupada
                      ? null
                      : () => Navigator.of(context).push<void>(
                          MaterialPageRoute(
                            builder: (_) => _RealidadeDaAlternativaTela(
                              api: widget.api,
                              alternativa: dados,
                            ),
                          ),
                        ),
                  icon: const Icon(Icons.call_split_rounded),
                  label: const Text('Criar realidade a partir da alternativa'),
                ),
              if (widget.edita) ...[
                TextButton(
                  onPressed: _ocupada ? null : () => _editar(dados),
                  child: const Text('Editar'),
                ),
                TextButton(
                  onPressed: _ocupada ? null : () => _excluir(dados),
                  child: const Text('Excluir'),
                ),
              ],
            ],
          ),
        ],
      ),
    ),
  );
}

class _AlternativaCartao extends StatelessWidget {
  const _AlternativaCartao({required this.dados});
  final Dados dados;

  @override
  Widget build(BuildContext context) => PainelCosmos(
    child: Column(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [
        if (classificacoesNarrativas[dados['classificacao']]
            case final String tipo)
          Chip(
            label: Text(tipo),
            side: const BorderSide(color: violeta),
          ),
        const SizedBox(height: 10),
        Text(
          dados['titulo'] as String,
          style: Theme.of(context).textTheme.titleLarge,
        ),
        const SizedBox(height: 8),
        SelectableText(dados['consequencia'] as String),
      ],
    ),
  );
}

class _CompararTela extends StatelessWidget {
  const _CompararTela({required this.itens});
  final List<Dados> itens;

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(title: const Text('Comparar alternativas')),
    body: ColunaCentral(
      children: [
        LayoutBuilder(
          builder: (context, area) {
            final largura = area.maxWidth < 680
                ? area.maxWidth
                : (area.maxWidth - 14) / 2;
            return Wrap(
              spacing: 14,
              runSpacing: 14,
              children: [
                for (final item in itens)
                  SizedBox(
                    width: largura,
                    child: _AlternativaCartao(dados: item),
                  ),
              ],
            );
          },
        ),
      ],
    ),
  );
}

Future<void> _abrirHistorico(
  BuildContext context,
  ParallelMeApi api,
  String rota,
  String campo,
) => Navigator.of(context).push<void>(
  MaterialPageRoute(
    builder: (_) => Scaffold(
      appBar: AppBar(title: const Text('Histórico de alterações')),
      body: ListaPaginada(
        api: api,
        rota: '$rota/historico',
        vazia: 'Ainda não há versões anteriores.',
        montar: (itens) => Column(
          children: [
            for (final item in itens)
              Padding(
                padding: const EdgeInsets.only(bottom: 10),
                child: Card(
                  child: ExpansionTile(
                    title: Text(item['titulo'] as String),
                    subtitle: Text(
                      horarioFormatado(context, item['alteradaEm'] as String),
                    ),
                    childrenPadding: const EdgeInsets.fromLTRB(16, 0, 16, 16),
                    expandedCrossAxisAlignment: CrossAxisAlignment.start,
                    children: [
                      if (classificacoesNarrativas[item['classificacao']]
                          case final String tipo)
                        Chip(label: Text(tipo)),
                      SelectableText(item[campo] as String),
                      const SizedBox(height: 8),
                      OutlinedButton.icon(
                        onPressed: () => Navigator.of(context).push<void>(
                          MaterialPageRoute(
                            builder: (_) => _CompararRevisaoTela(
                              api: api,
                              rota: rota,
                              anterior: item,
                              campo: campo,
                            ),
                          ),
                        ),
                        icon: const Icon(Icons.compare_arrows_rounded),
                        label: const Text('Comparar com a versão atual'),
                      ),
                    ],
                  ),
                ),
              ),
          ],
        ),
      ),
    ),
  ),
);

class _CompararRevisaoTela extends StatefulWidget {
  const _CompararRevisaoTela({
    required this.api,
    required this.rota,
    required this.anterior,
    required this.campo,
  });

  final ParallelMeApi api;
  final String rota;
  final Dados anterior;
  final String campo;

  @override
  State<_CompararRevisaoTela> createState() => _CompararRevisaoTelaState();
}

class _CompararRevisaoTelaState extends State<_CompararRevisaoTela> {
  late Future<Dados> _dados = widget.api.obter(widget.rota);

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(title: const Text('Comparar versões')),
    body: Leitura(
      futuro: _dados,
      recarregar: () => setState(() => _dados = widget.api.obter(widget.rota)),
      montar: (atual) => ColunaCentral(
        largura: 980,
        children: [
          LayoutBuilder(
            builder: (context, caixa) {
              final anterior = widget.anterior;
              final versoes = [
                _painel(
                  context,
                  anterior,
                  'Versão anterior',
                  horarioFormatado(context, anterior['alteradaEm'] as String),
                ),
                _painel(context, atual, 'Versão atual'),
              ];
              if (caixa.maxWidth < 650) {
                return Column(
                  crossAxisAlignment: CrossAxisAlignment.stretch,
                  children: [
                    versoes.first,
                    const SizedBox(height: 12),
                    versoes.last,
                  ],
                );
              }
              return Row(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: [
                  Expanded(child: versoes.first),
                  const SizedBox(width: 12),
                  Expanded(child: versoes.last),
                ],
              );
            },
          ),
        ],
      ),
    ),
  );

  Widget _painel(
    BuildContext context,
    Dados versao,
    String nome, [
    String? data,
  ]) => PainelCosmos(
    child: Column(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [
        Text(nome, style: Theme.of(context).textTheme.labelLarge),
        if (data != null) Text(data),
        const SizedBox(height: 10),
        Text(
          versao['titulo'] as String,
          style: Theme.of(context).textTheme.titleLarge,
        ),
        if (widget.campo == 'consequencia' &&
            classificacoesNarrativas[versao['classificacao']] is String)
          Chip(label: Text(classificacoesNarrativas[versao['classificacao']]!)),
        const Divider(height: 24),
        SelectableText(versao[widget.campo] as String),
      ],
    ),
  );
}
