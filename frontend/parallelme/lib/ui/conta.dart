import 'package:flutter/material.dart';

import '../api/parallelme_api.dart';
import 'ajuda.dart';
import 'cosmos.dart';
import 'privacidade.dart';
import 'foto_perfil.dart';
import 'perfil_conta.dart';
import 'preferencias_conta.dart';
import 'seguranca_conta.dart';

class ContaPainel extends StatefulWidget {
  const ContaPainel({
    super.key,
    required this.api,
    required this.conta,
    required this.recarregar,
  });

  final ParallelMeApi api;
  final Dados conta;
  final VoidCallback recarregar;

  @override
  State<ContaPainel> createState() => _ContaPainelState();
}

class _ContaPainelState extends State<ContaPainel> {
  bool _ocupado = false;
  String? _erro;

  Future<void> _executar(Future<void> Function() acao) async {
    if (_ocupado) return;
    setState(() {
      _ocupado = true;
      _erro = null;
    });
    try {
      await acao();
    } catch (erro) {
      if (mounted) setState(() => _erro = erroVisivel(erro));
    } finally {
      if (mounted) setState(() => _ocupado = false);
    }
  }

  Future<void> _politicas() async {
    await Navigator.of(context).push(
      MaterialPageRoute<void>(builder: (_) => _PoliticasTela(api: widget.api)),
    );
    if (mounted) widget.recarregar();
  }

  Future<void> _editar(Widget tela, String mensagem) async {
    final gravou = await Navigator.of(
      context,
    ).push<bool>(MaterialPageRoute(builder: (_) => tela));
    if (!mounted || gravou != true) return;
    ScaffoldMessenger.of(
      context,
    ).showSnackBar(SnackBar(content: Text(mensagem)));
    widget.recarregar();
  }

  Future<void> _etapa(Dados etapa, String acao) => _executar(() async {
    await widget.api.gravar(
      'POST',
      'api/usuarios/me/onboarding/${etapa['etapaOnboardingId']}/acao',
      {
        'acao': acao,
        if (acao == 'REABRIR')
          'quantidadeReaberturasEsperada': etapa['quantidadeReaberturas'],
      },
    );
    if (mounted) widget.recarregar();
  });

  @override
  Widget build(BuildContext context) {
    final perfil = objeto(widget.conta['perfil']);
    final onboarding = widget.conta['onboarding'];
    return ColunaCentral(
      largura: 800,
      children: [
        Text('Minha conta', style: Theme.of(context).textTheme.headlineMedium),
        const SizedBox(height: 18),
        if (_erro != null) ...[
          Aviso(_erro!, erro: true),
          const SizedBox(height: 14),
        ],
        PainelCosmos(
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              AvatarPerfil(api: widget.api, perfil: perfil),
              const SizedBox(height: 12),
              Text(
                '${perfil['nome']} ${perfil['sobrenome']}',
                style: Theme.of(context).textTheme.titleLarge,
              ),
              const SizedBox(height: 6),
              Text(
                perfil['email'] as String,
                style: TextStyle(
                  color: Theme.of(context).colorScheme.onSurfaceVariant,
                ),
              ),
              const SizedBox(height: 8),
              Text(
                perfil['emailConfirmado'] == true
                    ? 'E-mail confirmado'
                    : 'Confirmação de e-mail pendente',
              ),
            ],
          ),
        ),
        const SizedBox(height: 16),
        Card(
          child: ListTile(
            leading: Icon(
              Icons.badge_outlined,
              color: Theme.of(context).colorScheme.primary,
            ),
            title: const Text('Editar perfil'),
            trailing: const Icon(Icons.chevron_right_rounded),
            onTap: _ocupado
                ? null
                : () => _editar(
                    EditarPerfilTela(api: widget.api, perfil: perfil),
                    'Perfil atualizado.',
                  ),
          ),
        ),
        const SizedBox(height: 10),
        Card(
          child: ListTile(
            leading: Icon(
              Icons.photo_camera_outlined,
              color: Theme.of(context).colorScheme.primary,
            ),
            title: const Text('Foto de perfil'),
            trailing: const Icon(Icons.chevron_right_rounded),
            onTap: _ocupado
                ? null
                : () => _editar(
                    FotoPerfilTela(api: widget.api, perfil: perfil),
                    'Foto de perfil atualizada.',
                  ),
          ),
        ),
        const SizedBox(height: 10),
        Card(
          child: ListTile(
            leading: Icon(
              Icons.tune_rounded,
              color: Theme.of(context).colorScheme.primary,
            ),
            title: const Text('Preferências'),
            trailing: const Icon(Icons.chevron_right_rounded),
            onTap: _ocupado
                ? null
                : () => _editar(
                    PreferenciasContaTela(api: widget.api),
                    'Preferências salvas.',
                  ),
          ),
        ),
        const SizedBox(height: 10),
        Card(
          child: ListTile(
            leading: Icon(
              Icons.shield_outlined,
              color: Theme.of(context).colorScheme.secondary,
            ),
            title: const Text('Segurança da conta'),
            trailing: const Icon(Icons.chevron_right_rounded),
            onTap: _ocupado
                ? null
                : () => Navigator.of(context).push<void>(
                    MaterialPageRoute(
                      builder: (_) => SegurancaContaTela(api: widget.api),
                    ),
                  ),
          ),
        ),
        const SizedBox(height: 10),
        Card(
          child: ListTile(
            leading: const Icon(Icons.support_agent_rounded),
            title: const Text('Central de Ajuda'),
            trailing: const Icon(Icons.chevron_right_rounded),
            onTap: _ocupado
                ? null
                : () => Navigator.of(context).push<void>(
                    MaterialPageRoute(
                      builder: (_) => AjudaTela(api: widget.api),
                    ),
                  ),
          ),
        ),
        const SizedBox(height: 10),
        Card(
          child: ListTile(
            leading: const Icon(Icons.privacy_tip_outlined),
            title: const Text('Privacidade e LGPD'),
            trailing: const Icon(Icons.chevron_right_rounded),
            onTap: _ocupado
                ? null
                : () => Navigator.of(context).push<void>(
                    MaterialPageRoute(
                      builder: (_) => PrivacidadeTela(api: widget.api),
                    ),
                  ),
          ),
        ),
        const SizedBox(height: 10),
        if (widget.conta['temPoliticasPendentes'] == true)
          Card(
            child: ListTile(
              leading: const Icon(Icons.verified_user_outlined, color: violeta),
              title: const Text('Documentos pendentes de aceite'),
              trailing: const Icon(Icons.chevron_right_rounded),
              onTap: _ocupado ? null : _politicas,
            ),
          ),
        if (onboarding is Dados && lista(onboarding['etapas']).isNotEmpty) ...[
          const SizedBox(height: 18),
          Text(
            'Primeiros passos',
            style: Theme.of(context).textTheme.titleLarge,
          ),
          const SizedBox(height: 8),
          LinearProgressIndicator(
            value:
                (onboarding['percentualProgresso'] as num)
                    .clamp(0, 100)
                    .toDouble() /
                100,
          ),
          const SizedBox(height: 7),
          Text(
            '${onboarding['percentualProgresso']}% concluído',
            style: TextStyle(
              color: Theme.of(context).colorScheme.onSurfaceVariant,
            ),
          ),
          const SizedBox(height: 12),
          for (final etapa in lista(onboarding['etapas'])) _passo(etapa),
        ],
        const SizedBox(height: 18),
        Align(
          alignment: Alignment.centerLeft,
          child: OutlinedButton.icon(
            onPressed: _ocupado ? null : () => _executar(widget.api.sair),
            icon: const Icon(Icons.logout_rounded),
            label: const Text('Sair da conta'),
          ),
        ),
      ],
    );
  }

  Widget _passo(Dados etapa) {
    final status = etapa['status'];
    final concluida = status == 'CONCLUIDA';
    final ignorada = status == 'IGNORADA';
    final descricao = etapa['descricao'] as String?;
    return Padding(
      padding: const EdgeInsets.only(bottom: 10),
      child: PainelCosmos(
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Text(
              etapa['nome'] as String,
              style: Theme.of(context).textTheme.titleMedium,
            ),
            if (descricao != null) ...[
              const SizedBox(height: 7),
              Text(descricao),
            ],
            if (concluida)
              Padding(
                padding: const EdgeInsets.only(top: 7),
                child: Text(
                  'Concluída',
                  style: TextStyle(
                    color: Theme.of(context).colorScheme.primary,
                  ),
                ),
              )
            else
              Wrap(
                spacing: 8,
                children: [
                  if (ignorada)
                    TextButton(
                      onPressed: _ocupado
                          ? null
                          : () => _etapa(etapa, 'REABRIR'),
                      child: const Text('Retomar'),
                    )
                  else ...[
                    TextButton(
                      onPressed: _ocupado
                          ? null
                          : () => _etapa(etapa, 'CONCLUIR'),
                      child: const Text('Marcar como concluída'),
                    ),
                    if (etapa['permitePular'] == true &&
                        etapa['obrigatoria'] != true)
                      TextButton(
                        onPressed: _ocupado
                            ? null
                            : () => _etapa(etapa, 'PULAR'),
                        child: const Text('Pular'),
                      ),
                  ],
                ],
              ),
          ],
        ),
      ),
    );
  }
}

class _PoliticasTela extends StatefulWidget {
  const _PoliticasTela({required this.api});
  final ParallelMeApi api;

  @override
  State<_PoliticasTela> createState() => _PoliticasTelaState();
}

class _PoliticasTelaState extends State<_PoliticasTela> {
  int _pagina = 1;
  late Future<List<Dados>> _dados = _listar();

  Future<List<Dados>> _listar() =>
      widget.api.listar('api/privacidade/politicas/pendentes?pagina=$_pagina');
  void _ir(int pagina) => setState(() {
    _pagina = pagina;
    _dados = _listar();
  });

  Future<void> _ler(Dados doc) async {
    final aceito = await Navigator.of(context).push<bool>(
      MaterialPageRoute(
        builder: (_) => _AceitePolitica(api: widget.api, doc: doc),
      ),
    );
    if (aceito == true && mounted) _ir(1);
  }

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(title: const Text('Termos e privacidade')),
    body: Leitura(
      futuro: _dados,
      recarregar: () => _ir(_pagina),
      montar: (dados) => ColunaCentral(
        largura: 800,
        children: [
          if (dados.isEmpty)
            Aviso(
              _pagina == 1
                  ? 'Seus aceites estão em dia.'
                  : 'Não há mais documentos pendentes para exibir.',
            ),
          for (final doc in dados)
            Padding(
              padding: const EdgeInsets.only(bottom: 10),
              child: Card(
                child: ListTile(
                  title: Text(doc['titulo'] as String),
                  subtitle: Text('Versão ${doc['versao']}'),
                  trailing: const Icon(Icons.chevron_right_rounded),
                  onTap: () => _ler(doc),
                ),
              ),
            ),
          if (_pagina > 1 || dados.length >= 30)
            Paginacao(
              pagina: _pagina,
              temProxima: _pagina < 10000 && dados.length >= 30,
              ir: _ir,
            ),
        ],
      ),
    ),
  );
}

class _AceitePolitica extends StatefulWidget {
  const _AceitePolitica({required this.api, required this.doc});
  final ParallelMeApi api;
  final Dados doc;

  @override
  State<_AceitePolitica> createState() => _AceitePoliticaState();
}

class _AceitePoliticaState extends State<_AceitePolitica> {
  bool _aceito = false;
  bool _ocupado = false;
  String? _erro;

  Future<void> _confirmar() async {
    if (!_aceito || _ocupado) return;
    setState(() {
      _ocupado = true;
      _erro = null;
    });
    try {
      await widget.api.gravar(
        'PUT',
        'api/privacidade/politicas/${widget.doc['politicaPrivacidadeId']}/aceite',
        {
          'conteudoHash': widget.doc['conteudoHash'],
          'versaoAplicativo': versaoAplicativo,
        },
      );
      if (mounted) Navigator.of(context).pop(true);
    } catch (erro) {
      if (mounted)
        setState(() {
          _ocupado = false;
          _erro = erroVisivel(erro);
        });
    }
  }

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(title: const Text('Ler documento')),
    body: ColunaCentral(
      largura: 800,
      children: [
        Text(
          widget.doc['titulo'] as String,
          style: Theme.of(context).textTheme.headlineMedium,
        ),
        const SizedBox(height: 12),
        Text(
          'Versão ${widget.doc['versao']}',
          style: TextStyle(
            color: Theme.of(context).colorScheme.onSurfaceVariant,
          ),
        ),
        const SizedBox(height: 16),
        SelectableText(widget.doc['conteudo'] as String),
        const SizedBox(height: 12),
        if (_erro != null) Aviso(_erro!, erro: true),
        CheckboxListTile(
          title: const Text('Li e aceito esta versão.'),
          value: _aceito,
          onChanged: _ocupado
              ? null
              : (valor) => setState(() => _aceito = valor == true),
        ),
        AcaoPrincipal(
          'Confirmar aceite',
          acao: _aceito ? _confirmar : null,
          ocupado: _ocupado,
        ),
      ],
    ),
  );
}

class NotificacoesPainel extends StatefulWidget {
  const NotificacoesPainel({super.key, required this.api});
  final ParallelMeApi api;

  @override
  State<NotificacoesPainel> createState() => _NotificacoesPainelState();
}

class _NotificacoesPainelState extends State<NotificacoesPainel> {
  int _pagina = 1;
  late Future<List<Dados>> _dados = _listar();
  bool _abrindo = false;
  String? _erro;

  Future<List<Dados>> _listar() =>
      widget.api.listar('api/notificacoes?pagina=$_pagina');
  void _ir(int pagina) => setState(() {
    _pagina = pagina;
    _dados = _listar();
    _erro = null;
  });

  Future<void> _abrir(Dados item) async {
    if (_abrindo) return;
    setState(() {
      _abrindo = true;
      _erro = null;
    });
    try {
      if (item['lida'] != true) {
        await widget.api.gravar(
          'PUT',
          'api/notificacoes/${item['notificacaoId']}/lida',
          {},
        );
      }
      if (!mounted) return;
      await showDialog<void>(
        context: context,
        builder: (context) => AlertDialog(
          title: Text(item['titulo'] as String),
          content: SingleChildScrollView(
            child: SelectableText(item['mensagem'] as String),
          ),
          actions: [
            TextButton(
              onPressed: () => Navigator.pop(context),
              child: const Text('Fechar'),
            ),
          ],
        ),
      );
      if (mounted && item['lida'] != true) _ir(_pagina);
    } catch (erro) {
      if (mounted) setState(() => _erro = erroVisivel(erro));
    } finally {
      if (mounted) setState(() => _abrindo = false);
    }
  }

  @override
  Widget build(BuildContext context) => Leitura(
    futuro: _dados,
    recarregar: () => _ir(_pagina),
    montar: (dados) => ColunaCentral(
      largura: 800,
      children: [
        Text('Notificações', style: Theme.of(context).textTheme.headlineMedium),
        const SizedBox(height: 18),
        if (_erro != null) ...[
          Aviso(_erro!, erro: true),
          const SizedBox(height: 14),
        ],
        if (dados.isEmpty)
          Aviso(
            _pagina == 1
                ? 'Você ainda não tem notificações.'
                : 'Não há mais notificações para exibir.',
          ),
        for (final item in dados)
          Padding(
            padding: const EdgeInsets.only(bottom: 10),
            child: Card(
              child: ListTile(
                leading: Icon(
                  item['lida'] == true
                      ? Icons.notifications_none_rounded
                      : Icons.notifications_active_outlined,
                  color: ciano,
                ),
                title: Text(item['titulo'] as String),
                subtitle: Text(
                  item['mensagem'] as String,
                  maxLines: 2,
                  overflow: TextOverflow.ellipsis,
                ),
                trailing: const Icon(Icons.chevron_right_rounded),
                onTap: _abrindo ? null : () => _abrir(item),
              ),
            ),
          ),
        if (_pagina > 1 || dados.length >= 30)
          Paginacao(
            pagina: _pagina,
            temProxima: _pagina < 10000 && dados.length >= 30,
            ir: _ir,
          ),
      ],
    ),
  );
}
