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

  Future<void> _abrir<T>(Widget tela) async {
    await Navigator.of(context)
        .push<T>(MaterialPageRoute(builder: (_) => tela));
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

  _EditarPapelParticipanteTela _editor(Dados item, PapelVida atual) =>
      _EditarPapelParticipanteTela(
        api: widget.api,
        rota: '$_rota/${item['participanteId']}/papel',
        vidaNome: widget.vidaNome,
        nome: item['nomeExibicao'] as String,
        atual: atual,
      );

  Future<void> _remover(Dados item) async {
    if (!await revisarAcao(
          context,
          titulo: 'Remover acesso',
          item: item['nomeExibicao'] as String,
          efeito: 'Esta pessoa perderá acesso à realidade e aos conteúdos compartilhados com ela.',
          confirmar: 'Remover acesso',
          icone: Icons.person_remove_outlined,
          dados: [
            ('Realidade', widget.vidaNome),
            if (PapelVida.de(item['papel']) case final PapelVida papel)
              ('Papel atual', papel.nome),
          ],
        ) ||
        !mounted)
      return;
    await _aplicar(
      () => widget.api.excluir('$_rota/${item['participanteId']}'),
      'Acesso removido.',
    );
  }

  Future<void> _sair(PapelVida? papel) async {
    if (!await revisarAcao(
          context,
          titulo: 'Sair desta realidade',
          item: widget.vidaNome,
          efeito: 'Você perderá o acesso à realidade. '
              'Para voltar, terá de receber e aceitar um novo convite.',
          confirmar: 'Sair da realidade',
          icone: Icons.logout_rounded,
          dados: [
            if (papel != null) ('Seu papel', papel.nome),
          ],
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
                                    vidaNome: widget.vidaNome,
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
            for (final item in participantes)
              _cartao(item, administra, proprietario, participantes),
            if (widget.ativa &&
                (papelAtual == PapelVida.editor ||
                    papelAtual == PapelVida.leitor))
              Align(
                alignment: Alignment.centerLeft,
                child: TextButton.icon(
                  onPressed: _ocupado ? null : () => _sair(papelAtual),
                  icon: const Icon(Icons.logout_rounded),
                  label: const Text('Sair da realidade'),
                ),
              ),
          ],
        );
      },
    ),
  );

  Widget _cartao(
    Dados item,
    bool administra,
    bool proprietario,
    List<Dados> participantes,
  ) {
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
          onTap: _ocupado
              ? null
              : () => _abrir<void>(
                  _DetalheParticipanteTela(
                    pessoa: item,
                    vidaNome: widget.vidaNome,
                    editor: editavel ? _editor(item, papel!) : null,
                    historico: proprietario
                        ? _HistoricoParticipantesTela(
                            api: widget.api,
                            rota: '$_rota/historico',
                            vidaNome: widget.vidaNome,
                            participantes: participantes,
                            usuarioAfetadoId: item['usuarioId'] as String,
                            nomeAfetado: item['nomeExibicao'] as String,
                          )
                        : null,
                  ),
                ),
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
                      ? _abrir<bool>(_editor(item, papel!))
                      : _remover(item),
                  itemBuilder: (_) => const [
                    PopupMenuItem(value: 'papel', child: Text('Alterar papel')),
                    PopupMenuItem(
                      value: 'remover',
                      child: Text('Remover acesso'),
                    ),
                  ],
                )
              : const Icon(Icons.chevron_right_rounded),
        ),
      ),
    );
  }
}

class _DetalheParticipanteTela extends StatelessWidget {
  const _DetalheParticipanteTela({
    required this.pessoa,
    required this.vidaNome,
    required this.historico,
    required this.editor,
  });

  final Dados pessoa;
  final String vidaNome;
  final Widget? historico;
  final Widget? editor;

  @override
  Widget build(BuildContext context) {
    final papel = PapelVida.de(pessoa['papel']);
    return Scaffold(
      appBar: AppBar(title: const Text('Acesso do participante')),
      body: ColunaCentral(
        largura: 680,
        children: [
          PainelCosmos(
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Text(vidaNome, style: Theme.of(context).textTheme.labelLarge),
                const SizedBox(height: 8),
                Text(
                  pessoa['nomeExibicao'] as String,
                  style: Theme.of(context).textTheme.headlineSmall,
                ),
                if (pessoa['ehUsuarioAtual'] == true) const Text('Sua conta'),
                const SizedBox(height: 12),
                StatusAcesso(
                  papel?.nome ?? 'Papel indisponível',
                  cor: papel?.cor ?? mutado,
                ),
                if (papel != null) ...[
                  const SizedBox(height: 8),
                  Text(papel.descricao),
                ],
              ],
            ),
          ),
          if (editor case final Widget tela) ...[
            const SizedBox(height: 14),
            FilledButton.icon(
              onPressed: () async {
                final alterou = await Navigator.of(context)
                    .push<bool>(MaterialPageRoute(builder: (_) => tela));
                if (alterou == true && context.mounted) {
                  Navigator.of(context).pop();
                }
              },
              icon: const Icon(Icons.manage_accounts_outlined),
              label: const Text('Alterar papel'),
            ),
          ],
          if (historico case final Widget tela) ...[
            const SizedBox(height: 14),
            FilledButton.tonalIcon(
              onPressed: () =>
                  Navigator.of(context)
                      .push<void>(MaterialPageRoute(builder: (_) => tela)),
              icon: const Icon(Icons.history_rounded),
              label: const Text('Ver histórico deste participante'),
            ),
          ],
        ],
      ),
    );
  }
}

class _EditarPapelParticipanteTela extends StatefulWidget {
  const _EditarPapelParticipanteTela({
    required this.api,
    required this.rota,
    required this.vidaNome,
    required this.nome,
    required this.atual,
  });

  final ParallelMeApi api;
  final String rota;
  final String vidaNome;
  final String nome;
  final PapelVida atual;

  @override
  State<_EditarPapelParticipanteTela> createState() =>
      _EditarPapelParticipanteTelaState();
}

class _EditarPapelParticipanteTelaState
    extends State<_EditarPapelParticipanteTela> {
  late PapelVida _papel = widget.atual;
  bool _ocupado = false;
  String? _erro;

  Future<void> _salvar() async {
    final papel = _papel;
    if (_ocupado || papel == widget.atual) return;
    final confirmou = await revisarAcao(
      context,
      titulo: 'Revisar papel do participante',
      item: widget.nome,
      efeito: 'O participante passará a ter as permissões do novo papel.',
      confirmar: 'Confirmar novo papel',
      icone: Icons.manage_accounts_outlined,
      dados: [('Papel atual', widget.atual.nome), ('Novo papel', papel.nome)],
    );
    if (!confirmou || !mounted || _ocupado) return;
    setState(() {
      _ocupado = true;
      _erro = null;
    });
    try {
      await widget.api.gravar('PUT', widget.rota, {'papel': papel.codigo});
      if (!mounted) return;
      ScaffoldMessenger.of(context)
          .showSnackBar(const SnackBar(content: Text('Papel atualizado.')));
      Navigator.of(context).pop(true);
    } catch (erro) {
      if (mounted) setState(() => _erro = erroVisivel(erro));
    } finally {
      if (mounted) setState(() => _ocupado = false);
    }
  }

  @override
  Widget build(BuildContext context) => PopScope(
    canPop: !_ocupado,
    child: Scaffold(
      appBar: AppBar(title: const Text('Alterar papel do participante')),
      body: ColunaCentral(
        largura: 680,
        children: [
          PainelCosmos(
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Text(widget.vidaNome),
                const SizedBox(height: 8),
                Text(
                  widget.nome,
                  style: Theme.of(context).textTheme.headlineSmall,
                ),
                const SizedBox(height: 8),
                Text('Papel atual: ${widget.atual.nome}'),
                const Divider(height: 32),
                SelecionarPapelVida(
                  papel: _papel,
                  alterar: _ocupado
                      ? null
                      : (valor) => setState(() => _papel = valor),
                ),
              ],
            ),
          ),
          const SizedBox(height: 14),
          if (_erro case final String erro) ...[
            Aviso(erro, erro: true),
            const SizedBox(height: 10),
          ],
          if (_ocupado) const LinearProgressIndicator(),
          FilledButton(
            onPressed: _ocupado || _papel == widget.atual ? null : _salvar,
            child: const Text('Salvar papel'),
          ),
        ],
      ),
    ),
  );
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
    required this.vidaNome,
    this.usuarioAfetadoId,
    this.nomeAfetado,
  });

  final ParallelMeApi api;
  final String rota;
  final List<Dados> participantes;
  final String vidaNome;
  final String? usuarioAfetadoId;
  final String? nomeAfetado;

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
            if (widget.usuarioAfetadoId case final String id)
              'usuarioAfetadoId': id,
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
              if (widget.nomeAfetado case final String nome) ...[
                Text(nome, style: Theme.of(context).textTheme.titleLarge),
                const SizedBox(height: 12),
              ],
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
                      trailing: const Icon(Icons.chevron_right_rounded),
                      onTap: () => Navigator.of(context).push<void>(
                        MaterialPageRoute(
                          builder: (_) => _DetalheEventoAcessoTela(
                            evento: evento,
                            vidaNome: widget.vidaNome,
                            nomes: nomes,
                          ),
                        ),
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

class _DetalheEventoAcessoTela extends StatelessWidget {
  const _DetalheEventoAcessoTela({
    required this.evento,
    required this.vidaNome,
    required this.nomes,
  });

  final Dados evento;
  final String vidaNome;
  final Map<Object?, String> nomes;

  @override
  Widget build(BuildContext context) {
    final email = evento['emailAfetado'] as String?;
    final afetadoId = evento['usuarioAfetadoId'];
    final responsavelId = evento['usuarioResponsavelId'];
    final afetado = nomes[afetadoId] ?? email;
    final responsavel = nomes[responsavelId];
    final anterior = PapelVida.de(evento['papelAnterior']);
    final novo = PapelVida.de(evento['papelNovo']);
    return Scaffold(
      appBar: AppBar(title: const Text('Detalhes do evento de acesso')),
      body: ColunaCentral(
        largura: 680,
        children: [
          PainelCosmos(
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Text(vidaNome),
                const SizedBox(height: 8),
                Text(
                  _eventos[evento['tipoEvento']] ?? 'Evento de acesso',
                  style: Theme.of(context).textTheme.headlineSmall,
                ),
                const SizedBox(height: 8),
                Text(horarioFormatado(context, evento['dataEvento'] as String)),
                if (afetadoId != null || afetado != null)
                  ListTile(
                    contentPadding: EdgeInsets.zero,
                    title: const Text('Pessoa afetada'),
                    subtitle: SelectableText(afetado ?? 'Nome indisponível'),
                  ),
                if (responsavelId != null)
                  ListTile(
                    contentPadding: EdgeInsets.zero,
                    title: const Text('Ação registrada por'),
                    subtitle: SelectableText(
                      responsavel ?? 'Nome indisponível',
                    ),
                  ),
                if (anterior != null || novo != null) ...[
                  const Divider(),
                  if (anterior != null)
                    Text('Papel anterior: ${anterior.nome}'),
                  if (novo != null) Text('Papel registrado: ${novo.nome}'),
                ],
                const SizedBox(height: 12),
                SelectableText(
                  'Referência do evento: ${evento['participanteHistoricoId']}',
                ),
              ],
            ),
          ),
        ],
      ),
    );
  }
}
