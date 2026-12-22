import 'package:flutter/material.dart';

import '../api/parallelme_api.dart';
import 'convites.dart';
import 'cosmos.dart';
import 'decisoes_ui.dart';
import 'participacao_ui.dart';
import 'transferencias.dart';

class ParticipantesTela extends StatefulWidget {
  const ParticipantesTela({
    super.key,
    required this.api,
    required this.rotaVida,
    required this.vidaNome,
    required this.ativa,
  });

  final ParallelMeApi api;
  final String rotaVida;
  final String vidaNome;
  final bool ativa;

  @override
  State<ParticipantesTela> createState() => _ParticipantesTelaState();
}

class _ParticipantesTelaState extends State<ParticipantesTela> {
  String get _rota => '${widget.rotaVida}/participantes';
  late Future<Dados> _dados = widget.api.obter(_rota);
  bool _ocupado = false;
  String? _erro;

  void _recarregar() => setState(() {
    _dados = widget.api.obter(_rota);
    _erro = null;
  });

  Future<void> _abrir(Widget tela) async {
    await Navigator.of(
      context,
    ).push<void>(MaterialPageRoute(builder: (_) => tela));
    if (mounted) _recarregar();
  }

  Future<void> _aplicar(
    Future<Object?> Function() acao,
    String aviso, {
    bool saiu = false,
  }) async {
    if (_ocupado) return;
    setState(() {
      _ocupado = true;
      _erro = null;
    });
    try {
      await acao();
      if (!mounted) return;
      ScaffoldMessenger.of(
        context,
      ).showSnackBar(SnackBar(content: Text(aviso)));
      if (saiu) {
        Navigator.of(context).pop(true);
      } else {
        _recarregar();
      }
    } catch (erro) {
      if (mounted) setState(() => _erro = erroVisivel(erro));
    } finally {
      if (mounted) setState(() => _ocupado = false);
    }
  }

  Future<void> _editarPapel(Dados item, PapelVida atual) async {
    var nova = atual;
    final escolha = await showDialog<PapelVida>(
      context: context,
      builder: (context) => StatefulBuilder(
        builder: (context, atualizar) => AlertDialog(
          title: Text(item['nomeExibicao'] as String),
          content: SingleChildScrollView(
            child: SelecionarPapelVida(
              papel: nova,
              alterar: (papel) => atualizar(() => nova = papel),
            ),
          ),
          actions: [
            TextButton(
              onPressed: () => Navigator.pop(context),
              child: const Text('Voltar'),
            ),
            FilledButton(
              onPressed: nova == atual
                  ? null
                  : () => Navigator.pop(context, nova),
              child: const Text('Salvar papel'),
            ),
          ],
        ),
      ),
    );
    if (escolha == null || !mounted) return;
    await _aplicar(
      () => widget.api.gravar('PUT', '$_rota/${item['participanteId']}/papel', {
        'papel': escolha.codigo,
      }),
      'Papel atualizado.',
    );
  }

  Future<void> _remover(Dados item) async {
    if (!await confirmarAcao(
          context,
          'Remover acesso?',
          '${item['nomeExibicao']} perderá o acesso à realidade e aos conteúdos compartilhados.',
          'Remover',
        ) ||
        !mounted)
      return;
    await _aplicar(
      () => widget.api.excluir('$_rota/${item['participanteId']}'),
      'Acesso removido.',
    );
  }

  Future<void> _sair() async {
    if (!await confirmarAcao(
          context,
          'Sair desta realidade?',
          'Você perderá seu acesso. Para voltar, precisará de um novo convite.',
          'Sair da realidade',
        ) ||
        !mounted)
      return;
    await _aplicar(
      () => widget.api.gravar('POST', '$_rota/sair', {}),
      'Você saiu da realidade.',
      saiu: true,
    );
  }

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(
      title: const Text('Participantes'),
      actions: [
        IconButton(
          tooltip: 'Atualizar participantes',
          icon: const Icon(Icons.refresh_rounded),
          onPressed: _ocupado ? null : _recarregar,
        ),
      ],
    ),
    body: Leitura(
      futuro: _dados,
      recarregar: _recarregar,
      montar: (dados) {
        final participantes = lista(dados['participantes']);
        final perfis = participantes.where((p) => p['ehUsuarioAtual'] == true);
        final atual = perfis.isEmpty ? null : perfis.first;
        final papelAtual = PapelVida.de(atual?['papel']);
        final proprietario = papelAtual == PapelVida.proprietario;
        final administra = proprietario && widget.ativa;
        return ColunaCentral(
          largura: 850,
          children: [
            PainelCosmos(
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: [
                  const Icon(Icons.groups_outlined, color: ciano, size: 35),
                  const SizedBox(height: 10),
                  Text(
                    widget.vidaNome,
                    style: Theme.of(context).textTheme.headlineMedium,
                  ),
                  const SizedBox(height: 10),
                  Text(
                    participantes.length == 1
                        ? '1 participante'
                        : '${participantes.length} participantes',
                    style: TextStyle(
                      color: Theme.of(context).colorScheme.onSurfaceVariant,
                    ),
                  ),
                  if (papelAtual != null) ...[
                    const SizedBox(height: 8),
                    StatusAcesso(
                      'Seu papel · ${papelAtual.nome}',
                      cor: papelAtual.cor,
                    ),
                  ],
                  const SizedBox(height: 10),
                  Wrap(
                    spacing: 8,
                    runSpacing: 8,
                    children: [
                      if (administra)
                        FilledButton.icon(
                          onPressed: _ocupado
                              ? null
                              : () => _abrir(
                                  ConvitesRealidadeTela(
                                    api: widget.api,
                                    rotaVida: widget.rotaVida,
                                    vidaNome: widget.vidaNome,
                                  ),
                                ),
                          icon: const Icon(Icons.mail_outline_rounded),
                          label: const Text('Convites'),
                        ),
                      if (widget.ativa && atual != null)
                        OutlinedButton.icon(
                          onPressed: _ocupado
                              ? null
                              : () => _abrir(
                                  TransferenciasTela(
                                    api: widget.api,
                                    vidaNome: widget.vidaNome,
                                    rotaVida: widget.rotaVida,
                                    usuarioId: atual['usuarioId'] as String,
                                    proprietario: proprietario,
                                    participantes: participantes,
                                  ),
                                ),
                          icon: const Icon(Icons.swap_horiz_rounded),
                          label: const Text('Transferências'),
                        ),
                      if (proprietario)
                        OutlinedButton.icon(
                          onPressed: _ocupado
                              ? null
                              : () => _abrir(
                                  _HistoricoParticipantesTela(
                                    api: widget.api,
                                    rota: '$_rota/historico',
                                    participantes: participantes,
                                  ),
                                ),
                          icon: const Icon(Icons.history_rounded),
                          label: const Text('Histórico de acesso'),
                        ),
                    ],
                  ),
                ],
              ),
            ),
            const SizedBox(height: 14),
            if (_ocupado) ...[
              const LinearProgressIndicator(),
              const SizedBox(height: 12),
            ],
            if (_erro != null) ...[
              Aviso(_erro!, erro: true),
              const SizedBox(height: 12),
            ],
            for (final item in participantes) _cartao(item, administra),
            if (widget.ativa &&
                (papelAtual == PapelVida.editor ||
                    papelAtual == PapelVida.leitor))
              Align(
                alignment: Alignment.centerLeft,
                child: TextButton.icon(
                  onPressed: _ocupado ? null : _sair,
                  icon: const Icon(Icons.logout_rounded),
                  label: const Text('Sair da realidade'),
                ),
              ),
          ],
        );
      },
    ),
  );

  Widget _cartao(Dados item, bool administra) {
    final papel = PapelVida.de(item['papel']);
    final voce = item['ehUsuarioAtual'] == true;
    final editavel =
        administra &&
        !voce &&
        (papel == PapelVida.editor || papel == PapelVida.leitor);
    return Padding(
      padding: const EdgeInsets.only(bottom: 10),
      child: Card(
        child: ListTile(
          leading: Container(
            width: 44,
            height: 44,
            decoration: BoxDecoration(
              color: (papel?.cor ?? mutado).withValues(alpha: .10),
              shape: BoxShape.circle,
            ),
            child: Icon(
              papel == PapelVida.proprietario
                  ? Icons.shield_outlined
                  : Icons.person_outline_rounded,
              color: papel?.cor ?? mutado,
            ),
          ),
          title: Text(item['nomeExibicao'] as String),
          subtitle: Text(
            '${papel?.nome ?? 'Papel indisponível'}${voce ? ' · Você' : ''}',
            style: TextStyle(
              color: corEmSuperficie(context, papel?.cor ?? mutado),
            ),
          ),
          trailing: editavel
              ? PopupMenuButton<String>(
                  tooltip: 'Ações de acesso',
                  enabled: !_ocupado,
                  onSelected: (acao) => acao == 'papel'
                      ? _editarPapel(item, papel!)
                      : _remover(item),
                  itemBuilder: (_) => const [
                    PopupMenuItem(value: 'papel', child: Text('Alterar papel')),
                    PopupMenuItem(
                      value: 'remover',
                      child: Text('Remover acesso'),
                    ),
                  ],
                )
              : null,
        ),
      ),
    );
  }
}

const _eventos = {
  1: 'Convite enviado',
  2: 'Convite aceito',
  3: 'Convite recusado',
  4: 'Participante removido',
  5: 'Saída voluntária',
  6: 'Papel alterado',
  7: 'Propriedade transferida',
  8: 'Convite revogado',
  9: 'Participação reativada',
  10: 'Propriedade inicial registrada',
  11: 'Convite reenviado',
  12: 'Transferência solicitada',
  13: 'Transferência recusada',
  14: 'Transferência cancelada',
};

class _HistoricoParticipantesTela extends StatefulWidget {
  const _HistoricoParticipantesTela({
    required this.api,
    required this.rota,
    required this.participantes,
  });

  final ParallelMeApi api;
  final String rota;
  final List<Dados> participantes;

  @override
  State<_HistoricoParticipantesTela> createState() =>
      _HistoricoParticipantesTelaState();
}

class _HistoricoParticipantesTelaState
    extends State<_HistoricoParticipantesTela> {
  int _pagina = 1;
  int _filtro = 0;
  late Future<Dados> _dados = _carregar();

  Future<Dados> _carregar() => widget.api.obter(
    Uri.parse(widget.rota)
        .replace(
          queryParameters: {
            'pagina': '$_pagina',
            if (_filtro != 0) 'tipoEvento': '$_filtro',
          },
        )
        .toString(),
  );

  void _ir(int pagina) => setState(() {
    _pagina = pagina;
    _dados = _carregar();
  });

  @override
  Widget build(BuildContext context) {
    final nomes = {
      for (final item in widget.participantes)
        item['usuarioId']: item['nomeExibicao'] as String,
    };
    return Scaffold(
      appBar: AppBar(title: const Text('Histórico de acesso')),
      body: Leitura(
        futuro: _dados,
        recarregar: () => _ir(_pagina),
        montar: (dados) {
          final eventos = lista(dados['eventos']);
          final total = dados['total'] as int;
          final tamanho = dados['tamanhoPagina'] as int;
          return ColunaCentral(
            largura: 850,
            children: [
              DropdownButtonFormField<int>(
                initialValue: _filtro,
                isExpanded: true,
                decoration: const InputDecoration(
                  labelText: 'Filtrar por evento',
                ),
                items: [
                  const DropdownMenuItem(
                    value: 0,
                    child: Text('Todos os eventos'),
                  ),
                  for (final evento in _eventos.entries)
                    DropdownMenuItem(
                      value: evento.key,
                      child: Text(evento.value),
                    ),
                ],
                onChanged: (valor) {
                  _filtro = valor ?? 0;
                  _ir(1);
                },
              ),
              const SizedBox(height: 14),
              if (eventos.isEmpty) const Aviso('Nenhum evento para exibir.'),
              for (final evento in eventos)
                Padding(
                  padding: const EdgeInsets.only(bottom: 10),
                  child: Card(
                    child: ListTile(
                      leading: const Icon(
                        Icons.history_rounded,
                        color: violeta,
                      ),
                      title: Text(
                        _eventos[evento['tipoEvento']] ?? 'Evento de acesso',
                      ),
                      subtitle: Text(
                        [
                          if ((nomes[evento['usuarioAfetadoId']] ??
                                  evento['emailAfetado'])
                              case final String alvo)
                            alvo,
                          if (PapelVida.de(evento['papelAnterior'])
                              case final PapelVida anterior)
                            'Papel anterior: ${anterior.nome}',
                          if (PapelVida.de(evento['papelNovo'])
                              case final PapelVida novo)
                            'Papel registrado: ${novo.nome}',
                          horarioFormatado(
                            context,
                            evento['dataEvento'] as String,
                          ),
                        ].join('\n'),
                      ),
                    ),
                  ),
                ),
              if (_pagina > 1 || total > tamanho)
                Paginacao(
                  pagina: _pagina,
                  temProxima: _pagina * tamanho < total,
                  ir: _ir,
                ),
            ],
          );
        },
      ),
    );
  }
}
