import 'package:flutter/material.dart';

import '../api/parallelme_api.dart';
import 'cosmos.dart';
import 'finalizacao_fluxo.dart';
import 'decisoes_ui.dart';
import 'missao_etapas.dart';
import 'missao_lembretes.dart';

part 'agenda_missoes.dart';

const _rotaMissoes = 'api/missoes';
const _status = {
  1: 'Pendente',
  2: 'Em andamento',
  3: 'Concluída',
  4: 'Cancelada',
};
const _cores = {1: ambarMissao, 2: ciano, 3: verdeMissao, 4: mutado};

Future<void> criarOuAbrirMissao(
  BuildContext context,
  ParallelMeApi api, {
  Dados? origem,
}) async {
  final id = await Navigator.of(context).push<String>(
    MaterialPageRoute(
      builder: (_) => EditorDecisaoTela(
        api: api,
        rota: _rotaMissoes,
        tipo: TipoDecisao.missao,
        origem: origem,
      ),
    ),
  );
  if (id != null && context.mounted) await abrirMissao(context, api, id);
}

Future<void> abrirMissao(BuildContext context, ParallelMeApi api, String id) =>
    Navigator.of(context).push<void>(
      MaterialPageRoute(
        builder: (_) => _MissaoTela(
          api: api,
          rota: '$_rotaMissoes/${Uri.encodeComponent(id)}',
        ),
      ),
    );

class MissoesPainel extends StatefulWidget {
  const MissoesPainel({super.key, required this.api});
  final ParallelMeApi api;

  @override
  State<MissoesPainel> createState() => _MissoesPainelState();
}

class _MissoesPainelState extends State<MissoesPainel> {
  int _filtro = 0;
  int _versao = 0;
  late Future<Dados> _resumo = widget.api.obter('$_rotaMissoes/resumo');

  void _atualizar() => setState(() {
    _resumo = widget.api.obter('$_rotaMissoes/resumo');
    _versao++;
  });

  Future<void> _abrirPainelMissao(Widget tela) async {
    await Navigator.of(context)
        .push<void>(MaterialPageRoute(builder: (_) => tela));
    if (mounted) _atualizar();
  }

  Future<void> _nova() async {
    await criarOuAbrirMissao(context, widget.api);
    if (mounted) _atualizar();
  }

  Future<void> _abrir(String id) async {
    await abrirMissao(context, widget.api, id);
    if (mounted) _atualizar();
  }

  @override
  Widget build(BuildContext context) => ListaPaginada(
    api: widget.api,
    rota: _filtro == 0 ? _rotaMissoes : '$_rotaMissoes?status=$_filtro',
    versao: _versao,
    vazia: _filtro == 0
        ? 'Crie sua primeira missão ou transforme uma alternativa em ação.'
        : 'Nenhuma missão com este status.',
    cabecalho: [
      Wrap(
        spacing: 16,
        runSpacing: 12,
        alignment: WrapAlignment.spaceBetween,
        crossAxisAlignment: WrapCrossAlignment.center,
        children: [
          Text(
            'Missões Reais',
            style: Theme.of(context).textTheme.headlineMedium,
          ),
          FilledButton.icon(
            onPressed: _nova,
            icon: const Icon(Icons.add_rounded),
            label: const Text('Nova missão'),
          ),
          OutlinedButton.icon(
            onPressed: () =>
                _abrirPainelMissao(_AgendaMissoes(api: widget.api)),
            icon: const Icon(Icons.notifications_outlined),
            label: const Text('Agenda de lembretes'),
          ),
          TextButton(
            onPressed: () => _abrirPainelMissao(
              _MissoesPorPrazo(api: widget.api, filtro: _FiltroPrazo.vencidas),
            ),
            child: const Text('Missões vencidas'),
          ),
          TextButton(
            onPressed: () => _abrirPainelMissao(
              _MissoesPorPrazo(api: widget.api, filtro: _FiltroPrazo.proximas),
            ),
            child: const Text('Próximos prazos'),
          ),
        ],
      ),
      const SizedBox(height: 14),
      FutureBuilder(
        future: _resumo,
        builder: (context, estado) {
          if (estado.connectionState != ConnectionState.done)
            return const LinearProgressIndicator();
          if (estado.hasError)
            return Row(
              children: [
                Expanded(child: Aviso(erroVisivel(estado.error), erro: true)),
                IconButton(
                  onPressed: _atualizar,
                  tooltip: 'Atualizar resumo',
                  icon: const Icon(Icons.refresh_rounded),
                ),
              ],
            );
          final resumo = estado.data!;
          return Wrap(
            spacing: 10,
            runSpacing: 10,
            children: [
              _Indicador(
                valor: resumo['pendentes'],
                titulo: 'Pendentes',
                cor: ambarMissao,
              ),
              _Indicador(
                valor: resumo['emAndamento'],
                titulo: 'Em andamento',
                cor: ciano,
              ),
              _Indicador(
                valor: resumo['concluidas'],
                titulo: 'Concluídas',
                cor: verdeMissao,
              ),
              _Indicador(
                valor: resumo['vencidas'],
                titulo: 'Vencidas',
                cor: ambarMissao,
              ),
            ],
          );
        },
      ),
      const SizedBox(height: 16),
      Wrap(
        spacing: 8,
        runSpacing: 6,
        children: [
          ChoiceChip(
            label: const Text('Todas'),
            selected: _filtro == 0,
            onSelected: (_) => setState(() => _filtro = 0),
          ),
          for (final item in _status.entries)
            ChoiceChip(
              label: Text(item.value),
              selected: _filtro == item.key,
              onSelected: (_) => setState(() => _filtro = item.key),
            ),
        ],
      ),
      const SizedBox(height: 14),
    ],
    montar: (itens) => Column(
      children: [
        for (final item in itens)
          Padding(
            padding: const EdgeInsets.only(bottom: 10),
            child: _CartaoMissao(item: item, abrir: _abrir),
          ),
      ],
    ),
  );
}

class _Indicador extends StatelessWidget {
  const _Indicador({
    required this.valor,
    required this.titulo,
    required this.cor,
  });

  final Object? valor;
  final String titulo;
  final Color cor;

  @override
  Widget build(BuildContext context) => PainelCosmos(
    padding: const EdgeInsets.symmetric(horizontal: 16, vertical: 12),
    child: Column(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [
        Text(
          '$valor',
          style: Theme.of(context).textTheme.titleLarge?.copyWith(
            color: corEmSuperficie(context, cor),
            fontFamily: 'Orbitron',
          ),
        ),
        const SizedBox(height: 6),
        Text(titulo),
      ],
    ),
  );
}

class _MissaoTela extends StatefulWidget {
  const _MissaoTela({required this.api, required this.rota});
  final ParallelMeApi api;
  final String rota;

  @override
  State<_MissaoTela> createState() => _MissaoTelaState();
}

class _MissaoTelaState extends State<_MissaoTela> {
  late Future<Dados> _dados = widget.api.obter(widget.rota);
  bool _ocupada = false;
  String? _erro;

  void _atualizar() => setState(() {
    _dados = widget.api.obter(widget.rota);
  });

  Future<void> _editar(Dados dados) async {
    final id = await Navigator.of(context).push<String>(
      MaterialPageRoute(
        builder: (_) => EditorDecisaoTela(
          api: widget.api,
          rota: widget.rota,
          tipo: TipoDecisao.missao,
          atual: dados,
        ),
      ),
    );
    if (id != null && mounted) _atualizar();
  }

  Future<void> _mudarStatus(Dados dados, int status) async {
    if (_ocupada) return;
    if (status == 2) {
      final confirmou = await revisarAcao(
        context,
        titulo: 'Revisar início da missão',
        item: dados['titulo'] as String,
        efeito: 'A missão passará a aparecer como em andamento.',
        confirmar: 'Iniciar missão',
        icone: Icons.play_circle_outline,
      );
      if (!confirmou || !mounted || _ocupada) return;
    }
    final confirmacao = switch (status) {
      4 => (
        'Cancelar missão?',
        'A missão será encerrada como cancelada.',
        'Cancelar missão',
      ),
      _ => null,
    };
    if (confirmacao != null &&
        !await revisarAcao(
          context,
          titulo: confirmacao.$1,
          item: dados['titulo'] as String,
          efeito: confirmacao.$2,
          confirmar: confirmacao.$3,
          icone: Icons.flag_outlined,
        ))
      return;
    if (!mounted || _ocupada) return;
    setState(() {
      _ocupada = true;
      _erro = null;
    });
    try {
      await widget.api.gravar('PATCH', '${widget.rota}/status', {
        'statusMissao': status,
        'versaoRegistro': dados['versaoRegistro'],
      });
      if (mounted) _atualizar();
    } catch (erro) {
      if (mounted) setState(() => _erro = erroVisivel(erro));
    } finally {
      if (mounted) setState(() => _ocupada = false);
    }
  }

  Future<void> _excluir(Dados dados) async {
    if (_ocupada) return;
    if (!await revisarAcao(
          context,
          titulo: 'Excluir missão',
          item: dados['titulo'] as String,
          efeito: 'A missão, as etapas e os lembretes associados serão removidos.',
          confirmar: 'Excluir missão',
          icone: Icons.flag_outlined,
          dados: [
            ('Situação', _status[dados['statusMissao']] ?? 'Indisponível'),
            if (dados['prazo'] case final String dia)
              ('Prazo', prazoFormatado(context, dia)),
            ('Ação planejada', dados['acaoPlanejada'] as String),
          ],
          complemento: _ProgressoMissao(api: widget.api, rota: '${widget.rota}/progresso'),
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

  Future<void> _abrir(Widget tela) async {
    await Navigator.of(
      context,
    ).push<void>(MaterialPageRoute(builder: (_) => tela));
    if (mounted) _atualizar();
  }

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(
      title: const Text('Missão real'),
      actions: [
        IconButton(
          onPressed: _ocupada ? null : _atualizar,
          icon: const Icon(Icons.refresh_rounded),
          tooltip: 'Atualizar missão',
        ),
      ],
    ),
    body: Leitura(
      futuro: _dados,
      recarregar: _atualizar,
      montar: (dados) {
        final status = dados['statusMissao'] as int;
        final aberta = status == 1 || status == 2;
        return ColunaCentral(
          largura: 850,
          children: [
            PainelCosmos(
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: [
                  Wrap(
                    spacing: 8,
                    runSpacing: 8,
                    children: [
                      Chip(
                        label: Text(_status[status] ?? 'Status indisponível'),
                        side: BorderSide(color: _cores[status] ?? borda),
                      ),
                      if (dados['alternativaOrigemId'] != null)
                        const Chip(
                          avatar: Icon(Icons.alt_route_rounded),
                          label: Text('Veio de uma alternativa'),
                        ),
                      if (dados['prazo'] case final String dia)
                        Chip(
                          avatar: const Icon(Icons.event_outlined),
                          label: Text('Prazo ${prazoFormatado(context, dia)}'),
                        ),
                    ],
                  ),
                  const SizedBox(height: 14),
                  Text(
                    dados['titulo'] as String,
                    style: Theme.of(context).textTheme.headlineMedium,
                  ),
                  const SizedBox(height: 12),
                  SelectableText(dados['acaoPlanejada'] as String),
                  if (dados['dataConclusao'] case final String data) ...[
                    const SizedBox(height: 8),
                    Text('Concluída em ${horarioFormatado(context, data)}'),
                  ],
                  if (_ocupada) ...[
                    const SizedBox(height: 12),
                    const LinearProgressIndicator(),
                  ],
                  if (_erro != null) ...[
                    const SizedBox(height: 12),
                    Aviso(_erro!, erro: true),
                  ],
                  const SizedBox(height: 12),
                  Wrap(
                    spacing: 8,
                    runSpacing: 8,
                    children: [
                      if (aberta) ...[
                        FilledButton.tonal(
                          onPressed: _ocupada
                              ? null
                              : () => _mudarStatus(dados, status == 1 ? 2 : 1),
                          child: Text(
                            status == 1 ? 'Iniciar' : 'Marcar como pendente',
                          ),
                        ),
                        OutlinedButton(
                          onPressed: _ocupada
                              ? null
                              : () => _abrir(
                                  _RevisarConclusaoMissao(
                                    api: widget.api,
                                    rota: widget.rota,
                                  ),
                                ),
                          child: const Text('Concluir'),
                        ),
                        TextButton(
                          onPressed: _ocupada
                              ? null
                              : () => _mudarStatus(dados, 4),
                          child: const Text('Cancelar missão'),
                        ),
                        TextButton(
                          onPressed: _ocupada ? null : () => _editar(dados),
                          child: const Text('Editar'),
                        ),
                      ],
                      TextButton(
                        onPressed: _ocupada ? null : () => _excluir(dados),
                        child: const Text('Excluir'),
                      ),
                    ],
                  ),
                ],
              ),
            ),
            const SizedBox(height: 14),
            Card(
              child: Column(
                children: [
                  ListTile(
                    leading: const Icon(Icons.checklist_rounded, color: ciano),
                    title: const Text('Etapas'),
                    trailing: const Icon(Icons.chevron_right_rounded),
                    onTap: _ocupada
                        ? null
                        : () => _abrir(
                            EtapasMissaoTela(
                              api: widget.api,
                              rota: '${widget.rota}/etapas',
                              edita: aberta,
                            ),
                          ),
                  ),
                  ListTile(
                    leading: const Icon(
                      Icons.insights_outlined,
                      color: violeta,
                    ),
                    title: const Text('Progresso da missão'),
                    trailing: const Icon(Icons.chevron_right_rounded),
                    onTap: _ocupada
                        ? null
                        : () => _abrir(
                            _ProgressoMissaoTela(
                              api: widget.api,
                              rota: widget.rota,
                              titulo: dados['titulo'] as String,
                              edita: aberta,
                            ),
                          ),
                  ),
                  Padding(
                    padding: const EdgeInsets.fromLTRB(16, 0, 16, 16),
                    child: _ProgressoMissao(
                      api: widget.api,
                      rota: '${widget.rota}/progresso',
                    ),
                  ),
                ],
              ),
            ),
            const SizedBox(height: 14),
            Card(
              child: ListTile(
                leading: const Icon(
                  Icons.notifications_outlined,
                  color: violeta,
                ),
                title: const Text('Lembretes'),
                trailing: const Icon(Icons.chevron_right_rounded),
                onTap: _ocupada
                    ? null
                    : () => _abrir(
                        LembretesMissaoTela(
                          api: widget.api,
                          rota: '${widget.rota}/lembretes',
                          agenda: aberta,
                        ),
                      ),
              ),
            ),
          ],
        );
      },
    ),
  );
}

class _ProgressoMissao extends StatefulWidget {
  const _ProgressoMissao({required this.api, required this.rota});
  final ParallelMeApi api;
  final String rota;

  @override
  State<_ProgressoMissao> createState() => _ProgressoMissaoState();
}

class _ProgressoMissaoState extends State<_ProgressoMissao> {
  late final Future<Dados> _dados = widget.api.obter(widget.rota);

  @override
  Widget build(BuildContext context) => FutureBuilder(
    future: _dados,
    builder: (context, estado) {
      if (estado.connectionState != ConnectionState.done)
        return const LinearProgressIndicator();
      if (estado.hasError) return Aviso(erroVisivel(estado.error), erro: true);
      final total = estado.data!['total'] as int;
      final feitas = estado.data!['concluidas'] as int;
      final vencidas = estado.data!['vencidas'] as int;
      if (total == 0)
        return const Align(
          alignment: Alignment.centerLeft,
          child: Text('Nenhuma etapa'),
        );
      return Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Text('$feitas de $total etapas concluídas'),
          const SizedBox(height: 8),
          LinearProgressIndicator(
            value: (feitas / total).clamp(0.0, 1.0).toDouble(),
            color: verdeMissao,
          ),
          if (vencidas > 0) ...[
            const SizedBox(height: 8),
            Text(
              vencidas == 1 ? '1 etapa vencida' : '$vencidas etapas vencidas',
              style: TextStyle(color: corEmSuperficie(context, ambarMissao)),
            ),
          ],
        ],
      );
    },
  );
}

class _ProgressoMissaoTela extends StatefulWidget {
  const _ProgressoMissaoTela({
    required this.api,
    required this.rota,
    required this.titulo,
    required this.edita,
  });

  final ParallelMeApi api;
  final String rota;
  final String titulo;
  final bool edita;

  @override
  State<_ProgressoMissaoTela> createState() => _ProgressoMissaoTelaState();
}

class _ProgressoMissaoTelaState extends State<_ProgressoMissaoTela> {
  late Future<Dados> _dados = _carregar();
  Future<Dados> _carregar() => widget.api.obter('${widget.rota}/progresso');

  void _atualizar() => setState(() => _dados = _carregar());

  Future<void> _etapas(bool concluidas) async {
    await Navigator.of(context).push<void>(
      MaterialPageRoute(
        builder: (_) => EtapasMissaoTela(
          api: widget.api,
          rota: '${widget.rota}/etapas',
          edita: widget.edita,
          concluidas: concluidas,
        ),
      ),
    );
    if (mounted) _atualizar();
  }

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(title: const Text('Progresso da missão')),
    body: Leitura(
      futuro: _dados,
      recarregar: _atualizar,
      montar: (dados) {
        final total = dados['total'] as int;
        final feitas = dados['concluidas'] as int;
        final vencidas = dados['vencidas'] as int;
        return ColunaCentral(
          largura: 720,
          children: [
            PainelCosmos(
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: [
                  Text(
                    widget.titulo,
                    style: Theme.of(context).textTheme.headlineSmall,
                  ),
                  const SizedBox(height: 12),
                  Text('$feitas de $total etapas concluídas'),
                  const SizedBox(height: 8),
                  LinearProgressIndicator(
                    value: total == 0
                        ? 0
                        : (feitas / total).clamp(0.0, 1.0).toDouble(),
                    color: verdeMissao,
                    semanticsLabel: 'Progresso das etapas',
                  ),
                ],
              ),
            ),
            const SizedBox(height: 12),
            Card(
              child: ListTile(
                leading: const Icon(
                  Icons.pending_actions_outlined,
                  color: ambarMissao,
                ),
                title: Text('${total - feitas} etapas pendentes'),
                subtitle: vencidas == 0
                    ? null
                    : Text('$vencidas com prazo vencido'),
                trailing: const Icon(Icons.chevron_right_rounded),
                onTap: () => _etapas(false),
              ),
            ),
            const SizedBox(height: 8),
            Card(
              child: ListTile(
                leading: const Icon(Icons.task_alt_rounded, color: verdeMissao),
                title: Text('$feitas etapas concluídas'),
                trailing: const Icon(Icons.chevron_right_rounded),
                onTap: () => _etapas(true),
              ),
            ),
          ],
        );
      },
    ),
  );
}

class _RevisarConclusaoMissao extends StatefulWidget {
  const _RevisarConclusaoMissao({required this.api, required this.rota});

  final ParallelMeApi api;
  final String rota;

  @override
  State<_RevisarConclusaoMissao> createState() =>
      _RevisarConclusaoMissaoState();
}

class _RevisarConclusaoMissaoState extends State<_RevisarConclusaoMissao> {
  late Future<List<Dados>> _dados = _carregar();
  bool _ocupada = false;
  String? _erro;

  Future<List<Dados>> _carregar() => Future.wait([
    widget.api.obter(widget.rota),
    widget.api.obter('${widget.rota}/progresso'),
  ]);

  void _atualizar() => setState(() => _dados = _carregar());

  Future<void> _pendentes() async {
    await Navigator.of(context).push<void>(
      MaterialPageRoute(
        builder: (_) => EtapasMissaoTela(
          api: widget.api,
          rota: '${widget.rota}/etapas',
          edita: true,
          concluidas: false,
        ),
      ),
    );
    if (mounted) _atualizar();
  }

  Future<void> _concluir(Dados missao) async {
    if (_ocupada) return;
    setState(() {
      _ocupada = true;
      _erro = null;
    });
    try {
      await widget.api.gravar('PATCH', '${widget.rota}/status', {
        'statusMissao': 3,
        'versaoRegistro': missao['versaoRegistro'],
      });
      if (!mounted) return;
      await mostrarFinalizacaoFluxo(
        context,
        titulo: 'Missão concluída',
        resumo: 'A missão agora aparece entre as concluídas.',
        voltar: 'Voltar à missão',
        detalhes: [('Missão', missao['titulo'] as String)],
      );
      if (mounted) Navigator.of(context).pop();
    } catch (erro) {
      if (mounted) {
        setState(() {
          _ocupada = false;
          _erro = erroVisivel(erro);
        });
      }
    }
  }

  @override
  Widget build(BuildContext context) => PopScope(
    canPop: !_ocupada,
    child: Scaffold(
      appBar: AppBar(title: const Text('Revisar conclusão da missão')),
      body: Leitura(
        futuro: _dados,
        recarregar: _atualizar,
        montar: (dados) {
          final missao = dados.first;
          final progresso = dados.last;
          final total = progresso['total'] as int;
          final feitas = progresso['concluidas'] as int;
          final pendentes = total - feitas;
          final aberta =
              missao['statusMissao'] == 1 || missao['statusMissao'] == 2;
          return ColunaCentral(
            largura: 700,
            children: [
              Text(
                missao['titulo'] as String,
                style: Theme.of(context).textTheme.headlineSmall,
              ),
              const SizedBox(height: 12),
              if (!aberta)
                const Aviso('Esta missão já foi encerrada.')
              else ...[
                PainelCosmos(
                  child: Column(
                    crossAxisAlignment: CrossAxisAlignment.start,
                    children: [
                      Text(
                        total == 0
                            ? 'Nenhuma etapa cadastrada'
                            : '$feitas de $total etapas concluídas',
                      ),
                      if (pendentes > 0) ...[
                        const SizedBox(height: 8),
                        Text('Ainda há $pendentes etapas pendentes.'),
                        TextButton(
                          onPressed: _ocupada ? null : _pendentes,
                          child: const Text('Revisar etapas pendentes'),
                        ),
                      ],
                    ],
                  ),
                ),
                if (_erro case final String erro) ...[
                  const SizedBox(height: 12),
                  Aviso(erro, erro: true),
                  TextButton(
                    onPressed: _ocupada ? null : _atualizar,
                    child: const Text('Atualizar missão e etapas'),
                  ),
                ],
                const SizedBox(height: 14),
                AcaoPrincipal(
                  pendentes > 0
                      ? 'Concluir com etapas pendentes'
                      : 'Concluir missão',
                  ocupado: _ocupada,
                  acao: () => _concluir(missao),
                ),
              ],
            ],
          );
        },
      ),
    ),
  );
}
