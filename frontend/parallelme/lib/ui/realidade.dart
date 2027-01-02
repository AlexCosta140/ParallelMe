import 'package:flutter/material.dart';

import '../api/parallelme_api.dart';
import 'arquivos_realidade.dart';
import 'avatares_privados.dart';
import 'bifurcacoes.dart';
import 'capa_realidade.dart';
import 'chats_vida.dart';
import 'configuracoes_vida.dart';
import 'conversas.dart';
import 'cosmos.dart';
import 'decisoes_ui.dart';
import 'editor_vida.dart';
import 'linha_tempo.dart';
import 'participantes.dart';
import 'participacao_ui.dart';
import 'pesquisa_vida.dart';
import 'registros_vida.dart';

part 'registros_recentes.dart';
part 'atalhos_realidade.dart';

class RealidadeTela extends StatefulWidget {
  const RealidadeTela({
    super.key,
    required this.api,
    required this.vidaId,
    required this.usuarioId,
    this.apresentarPrimeirosRegistros = false,
  });

  final ParallelMeApi api;
  final String vidaId;
  final String usuarioId;
  final bool apresentarPrimeirosRegistros;

  @override
  State<RealidadeTela> createState() => _RealidadeTelaState();
}

class _RealidadeTelaState extends State<RealidadeTela> {
  String get _rota => 'api/vidas/${widget.vidaId}';
  late Future<Dados> _inicio = _carregar();
  late bool _apresentarPrimeirosRegistros = widget.apresentarPrimeirosRegistros;
  final _registrosCriados = <TipoRegistro>{};
  bool _conversaCriada = false;

  Future<Dados> _carregar() => widget.api.obter('$_rota/inicio');

  Future<void> _configuracoes() async {
    final naLixeira = await Navigator.of(context).push<bool>(
      MaterialPageRoute(
        builder: (_) =>
            ConfiguracoesVidaTela(api: widget.api, vidaId: widget.vidaId),
      ),
    );
    if (!mounted) return;
    if (naLixeira == true) {
      Navigator.of(context).pop();
    } else {
      setState(() => _inicio = _carregar());
    }
  }

  Future<void> _participantes(Dados vida) async {
    final saiu = await Navigator.of(context).push<bool>(
      MaterialPageRoute(
        builder: (_) => ParticipantesTela(
          api: widget.api,
          rotaVida: _rota,
          vidaNome: vida['nome'] as String,
          ativa: vida['statusVida'] == 1,
        ),
      ),
    );
    if (!mounted) return;
    if (saiu == true) {
      Navigator.of(context).pop();
    } else {
      setState(() => _inicio = _carregar());
    }
  }

  Future<void> _criarRegistro(TipoRegistro tipo, Dados dados) async {
    final gravou = await abrirNovoRegistro(
      context,
      api: widget.api,
      tipo: tipo,
      rota: '$_rota/${tipo.rota}',
      categorias: lista(dados[tipo.categoriasIniciais] ?? []),
      usuarioId: widget.usuarioId,
    );
    if (gravou == true && mounted && _apresentarPrimeirosRegistros) {
      setState(() => _registrosCriados.add(tipo));
    }
  }

  void _prepararConversa(Dados vida) {
    Navigator.of(context).push<void>(
      MaterialPageRoute(
        builder: (_) => PrepararConversaTela(
          api: widget.api,
          vidaId: widget.vidaId,
          vidaNome: vida['nome'] as String,
          usuarioId: widget.usuarioId,
          aoCriar: _apresentarPrimeirosRegistros
              ? () => setState(() => _conversaCriada = true)
              : null,
        ),
      ),
    );
  }

  void _abrirConversas(Dados vida, bool edita) {
    Navigator.of(context).push<void>(
      MaterialPageRoute(
        builder: (_) => ConversasTela(
          api: widget.api,
          vidaId: widget.vidaId,
          vidaNome: vida['nome'] as String,
          usuarioId: widget.usuarioId,
          edita: edita,
        ),
      ),
    );
  }

  void _abrirRecentes(Dados dados, String nome, bool edita) {
    Navigator.of(context).push<void>(
      MaterialPageRoute(
        builder: (_) => _RegistrosRecentesTela(
          api: widget.api,
          rota: _rota,
          vidaNome: nome,
          vidaId: widget.vidaId,
          usuarioId: widget.usuarioId,
          edita: edita,
          inicio: dados,
        ),
      ),
    );
  }

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(
      title: Text(
        _apresentarPrimeirosRegistros ? 'Primeiros registros' : 'Realidade',
      ),
    ),
    body: Leitura(
      futuro: _inicio,
      recarregar: () => setState(() => _inicio = _carregar()),
      montar: (dados) {
        final vida = objeto(dados['vida']);
        final ativa = vida['statusVida'] == 1;
        final proprietaria = vida['souProprietario'] == true;
        final edita = ativa && (vida['meuPapel'] == 1 || vida['meuPapel'] == 2);
        if (_apresentarPrimeirosRegistros && edita) {
          return _PrimeirosRegistros(
            nome: vida['nome'] as String,
            criados: _registrosCriados,
            criar: (tipo) => _criarRegistro(tipo, dados),
            conversaCriada: _conversaCriada,
            conversar: _conversaCriada
                ? () => _abrirConversas(vida, edita)
                : () => _prepararConversa(vida),
            abrirRecentes: () => _abrirRecentes(dados, vida['nome'] as String, edita),
            abrirRealidade: () =>
                setState(() => _apresentarPrimeirosRegistros = false),
          );
        }
        final descricao = vida['descricao'] as String?;
        return ColunaCentral(
          children: [
            if (vida['imagemCapaUrl'] != null)
              CapaRealidade(
                key: ValueKey(vida['versaoRegistro']),
                api: widget.api,
                rotaVida: _rota,
                altura: 240,
              ),
            PainelCosmos(
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: [
                  Icon(
                    iconeVida(vida['icone']),
                    color: corVida(vida['cor']),
                    size: 36,
                  ),
                  const SizedBox(height: 16),
                  Text(
                    vida['nome'] as String,
                    style: Theme.of(context).textTheme.headlineMedium,
                  ),
                  if (descricao != null && descricao.isNotEmpty) ...[
                    const SizedBox(height: 12),
                    Text(descricao),
                  ],
                  const SizedBox(height: 10),
                  Text(
                    proprietaria
                        ? 'Minha realidade'
                        : 'Realidade compartilhada',
                    style: TextStyle(
                      color: Theme.of(context).colorScheme.onSurfaceVariant,
                    ),
                  ),
                ],
              ),
            ),
            const SizedBox(height: 20),
            Wrap(
              spacing: 8,
              runSpacing: 8,
              children: [
                if (edita)
                  FilledButton.tonalIcon(
                    onPressed: () => Navigator.of(context).push<void>(
                      MaterialPageRoute(
                        builder: (_) => _CriarNaRealidadeTela(
                          nome: vida['nome'] as String,
                          criar: (tipo) => _criarRegistro(tipo, dados),
                          conversar: () => _prepararConversa(vida),
                        ),
                      ),
                    ),
                    icon: const Icon(Icons.add_rounded),
                    label: const Text('Criar na realidade'),
                  ),
                OutlinedButton.icon(
                  onPressed: () => Navigator.of(context).push<void>(
                    MaterialPageRoute(
                      builder: (_) => _SobreRealidadeTela(
                        api: widget.api,
                        rota: _rota,
                        usuarioId: widget.usuarioId,
                      ),
                    ),
                  ),
                  icon: const Icon(Icons.info_outline_rounded),
                  label: const Text('Sobre esta realidade'),
                ),
              ],
            ),
            const SizedBox(height: 14),
            if (!ativa)
              const Aviso('Esta realidade está inativa.')
            else ...[
              Padding(
                padding: const EdgeInsets.only(bottom: 14),
                child: Card(
                  child: ListTile(
                    leading: const Icon(Icons.history_rounded, color: ciano),
                    title: const Text('Registros recentes'),
                    subtitle: const Text('Retome suas histórias e memórias mais novas.'),
                    trailing: const Icon(Icons.chevron_right_rounded),
                    onTap: () => _abrirRecentes(dados, vida['nome'] as String, edita),
                  ),
                ),
              ),
              for (final tipo in TipoRegistro.values)
                Padding(
                  padding: const EdgeInsets.only(bottom: 14),
                  child: Card(
                    child: ListTile(
                      contentPadding: const EdgeInsets.symmetric(
                        horizontal: 24,
                        vertical: 12,
                      ),
                      leading: Icon(
                        tipo.icone,
                        color: tipo == TipoRegistro.historia ? ciano : violeta,
                      ),
                      title: Text(
                        tipo == TipoRegistro.historia
                            ? 'Histórias'
                            : 'Memórias',
                      ),
                      trailing: const Icon(Icons.chevron_right_rounded),
                      onTap: () => Navigator.of(context).push(
                        MaterialPageRoute<void>(
                          builder: (_) => RegistrosTela(
                            api: widget.api,
                            tipo: tipo,
                            rota: '$_rota/${tipo.rota}',
                            usuarioId: widget.usuarioId,
                            edita: edita,
                            gerenciaCategorias: proprietaria && ativa,
                            categorias: lista(
                              dados[tipo.categoriasIniciais] ?? [],
                            ),
                          ),
                        ),
                      ),
                    ),
                  ),
                ),
              Padding(
                padding: const EdgeInsets.only(bottom: 14),
                child: Card(
                  child: ListTile(
                    contentPadding: const EdgeInsets.symmetric(
                      horizontal: 24,
                      vertical: 12,
                    ),
                    leading: const Icon(Icons.forum_outlined, color: violeta),
                    title: const Text('Conversas com IA'),
                    trailing: const Icon(Icons.chevron_right_rounded),
                    onTap: () => _abrirConversas(vida, edita),
                  ),
                ),
              ),
            ],
            Card(
              child: ExpansionTile(
                leading: const Icon(Icons.tune_rounded),
                title: const Text('Ferramentas da realidade'),
                childrenPadding: const EdgeInsets.all(12),
                expandedCrossAxisAlignment: CrossAxisAlignment.stretch,
                children: [
                  Padding(
                    padding: const EdgeInsets.only(bottom: 14),
                    child: Card(
                      child: ListTile(
                        contentPadding: const EdgeInsets.symmetric(
                          horizontal: 24,
                          vertical: 12,
                        ),
                        leading: const Icon(Icons.groups_outlined, color: ciano),
                        title: const Text('Participantes'),
                        trailing: const Icon(Icons.chevron_right_rounded),
                        onTap: () => _participantes(vida),
                      ),
                    ),
                  ),
                  if (ativa)
                    Card(
                      child: ListTile(
                        leading: const Icon(Icons.forum_outlined, color: ciano),
                        title: const Text('Chat entre participantes'),
                        trailing: const Icon(Icons.chevron_right_rounded),
                        onTap: () => Navigator.of(context).push<void>(
                          MaterialPageRoute(
                            builder: (_) => ChatsVidaTela(
                              api: widget.api,
                              rotaVida: _rota,
                              usuarioId: widget.usuarioId,
                            ),
                          ),
                        ),
                      ),
                    ),
                  if (ativa)
                    Card(
                      child: ListTile(
                        leading: const Icon(Icons.face_outlined, color: ciano),
                        title: const Text('Avatares privados'),
                        trailing: const Icon(Icons.chevron_right_rounded),
                        onTap: () => Navigator.of(context).push<void>(
                          MaterialPageRoute(
                            builder: (_) => AvataresPrivadosTela(
                              api: widget.api,
                              rotaVida: _rota,
                              edita: edita,
                            ),
                          ),
                        ),
                      ),
                    ),
                  if (proprietaria)
                    Padding(
                      padding: const EdgeInsets.only(bottom: 14),
                      child: Card(
                        child: ListTile(
                          contentPadding: const EdgeInsets.symmetric(
                            horizontal: 24,
                            vertical: 12,
                          ),
                          leading: const Icon(Icons.settings_outlined, color: ciano),
                          title: const Text('Configurações'),
                          trailing: const Icon(Icons.chevron_right_rounded),
                          onTap: _configuracoes,
                        ),
                      ),
                    ),
                  if (proprietaria && ativa)
                    Align(
                      alignment: Alignment.centerLeft,
                      child: TextButton.icon(
                        onPressed: () async {
                          await Navigator.of(context).push<void>(
                            MaterialPageRoute(
                              builder: (_) => EditarCapaRealidadeTela(
                                api: widget.api,
                                rotaVida: _rota,
                              ),
                            ),
                          );
                          if (mounted) setState(() => _inicio = _carregar());
                        },
                        icon: const Icon(Icons.photo_outlined),
                        label: const Text('Gerenciar capa da realidade'),
                      ),
                    ),
                  if (ativa) ...[
                    Padding(
                      padding: const EdgeInsets.only(bottom: 14),
                      child: Card(
                        child: ListTile(
                          contentPadding: const EdgeInsets.symmetric(
                            horizontal: 24,
                            vertical: 12,
                          ),
                          leading: const Icon(Icons.search_rounded, color: ciano),
                          title: const Text('Pesquisar nesta realidade'),
                          trailing: const Icon(Icons.chevron_right_rounded),
                          onTap: () => Navigator.of(context).push<void>(
                            MaterialPageRoute(
                              builder: (_) => PesquisaVidaTela(
                                api: widget.api,
                                rotaVida: _rota,
                                vidaNome: vida['nome'] as String,
                                usuarioId: widget.usuarioId,
                                edita: edita,
                                inicio: dados,
                              ),
                            ),
                          ),
                        ),
                      ),
                    ),
                    Padding(
                      padding: const EdgeInsets.only(bottom: 14),
                      child: Card(
                        child: ListTile(
                          contentPadding: const EdgeInsets.symmetric(
                            horizontal: 24,
                            vertical: 12,
                          ),
                          leading: const Icon(
                            Icons.folder_open_rounded,
                            color: ciano,
                          ),
                          title: const Text('Arquivos da realidade'),
                          trailing: const Icon(Icons.chevron_right_rounded),
                          onTap: () => Navigator.of(context).push<void>(
                            MaterialPageRoute(
                              builder: (_) => ArquivosRealidadeTela(
                                api: widget.api,
                                rotaVida: _rota,
                              ),
                            ),
                          ),
                        ),
                      ),
                    ),
                    Card(
                      child: ListTile(
                        leading: const Icon(Icons.timeline_rounded, color: ciano),
                        title: const Text('Linha do tempo'),
                        trailing: const Icon(Icons.chevron_right_rounded),
                        onTap: () => Navigator.of(context).push<void>(
                          MaterialPageRoute(
                            builder: (_) => LinhaTempoTela(
                              api: widget.api,
                              rotaVida: _rota,
                              vidaNome: vida['nome'] as String,
                              usuarioId: widget.usuarioId,
                              editaRegistros: edita,
                              inicio: dados,
                            ),
                          ),
                        ),
                      ),
                    ),
                    const SizedBox(height: 14),
                    Card(
                      child: ListTile(
                        leading: const Icon(
                          Icons.collections_bookmark_outlined,
                          color: ciano,
                        ),
                        title: const Text('Coleções privadas'),
                        onTap: () => Navigator.of(context).push<void>(
                          MaterialPageRoute(
                            builder: (_) => ColecoesRegistrosTela(
                              api: widget.api,
                              rotaVida: _rota,
                              usuario: widget.usuarioId,
                              edita: edita,
                              inicio: dados,
                            ),
                          ),
                        ),
                      ),
                    ),
                    Card(
                      child: ListTile(
                        leading: const Icon(
                          Icons.delete_outline_rounded,
                          color: ciano,
                        ),
                        title: const Text('Lixeira de histórias e memórias'),
                        onTap: () => Navigator.of(context).push<void>(
                          MaterialPageRoute(
                            builder: (_) => LixeiraRegistrosTela(
                              api: widget.api,
                              rotaVida: _rota,
                            ),
                          ),
                        ),
                      ),
                    ),
                    Card(
                      child: ListTile(
                        contentPadding: const EdgeInsets.symmetric(
                          horizontal: 24,
                          vertical: 12,
                        ),
                        leading: const Icon(Icons.alt_route_rounded, color: ciano),
                        title: const Text('Bifurcações'),
                        trailing: const Icon(Icons.chevron_right_rounded),
                        onTap: () => Navigator.of(context).push<void>(
                          MaterialPageRoute(
                            builder: (_) => BifurcacoesTela(
                              api: widget.api,
                              vidaId: widget.vidaId,
                              vidaNome: vida['nome'] as String,
                              edita: edita,
                            ),
                          ),
                        ),
                      ),
                    ),
                  ],
                ],
              ),
            ),
          ],
        );
      },
    ),
  );
}

class _PrimeirosRegistros extends StatelessWidget {
  const _PrimeirosRegistros({
    required this.nome,
    required this.criados,
    required this.conversaCriada,
    required this.criar,
    required this.conversar,
    required this.abrirRealidade,
    required this.abrirRecentes,
  });

  final String nome;
  final Set<TipoRegistro> criados;
  final bool conversaCriada;
  final ValueChanged<TipoRegistro> criar;
  final VoidCallback conversar;
  final VoidCallback abrirRealidade;
  final VoidCallback abrirRecentes;

  @override
  Widget build(BuildContext context) => ColunaCentral(
    largura: 720,
    children: [
      PainelCosmos(
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            const Icon(
              Icons.check_circle_outline_rounded,
              color: ciano,
              size: 36,
            ),
            const SizedBox(height: 12),
            Text(nome, style: Theme.of(context).textTheme.headlineMedium),
            const SizedBox(height: 8),
            const Text('Sua realidade foi criada. Escolha como começar.'),
          ],
        ),
      ),
      const SizedBox(height: 16),
      for (final (tipo, titulo, descricao) in const [
        (
          TipoRegistro.historia,
          'Escrever uma história',
          'Narre um acontecimento desta realidade.',
        ),
        (
          TipoRegistro.memoria,
          'Registrar uma memória',
          'Guarde um fato ou uma lembrança que importa.',
        ),
      ]) ...[
        Card(
          child: ListTile(
            leading: Icon(tipo.icone, color: violeta),
            title: Text(titulo),
            subtitle: Text(
              criados.contains(tipo)
                  ? 'Registro salvo nesta realidade.'
                  : descricao,
            ),
            trailing: Icon(
              criados.contains(tipo)
                  ? Icons.check_rounded
                  : Icons.chevron_right_rounded,
            ),
            onTap: () => criar(tipo),
          ),
        ),
        const SizedBox(height: 10),
      ],
      Card(
        child: ListTile(
          leading: const Icon(Icons.forum_outlined, color: violeta),
          title: Text(
            conversaCriada
                ? 'Ver minhas conversas'
                : 'Conversar com meu Eu Paralelo',
          ),
          subtitle: Text(
            conversaCriada
                ? 'Primeira conversa criada nesta realidade.'
                : 'Prepare a primeira pergunta para esta realidade.',
          ),
          trailing: const Icon(Icons.chevron_right_rounded),
          onTap: conversar,
        ),
      ),
      const SizedBox(height: 16),
      if (criados.isNotEmpty)
        OutlinedButton.icon(
          onPressed: abrirRecentes,
          icon: const Icon(Icons.history_rounded),
          label: const Text('Ver registros recentes'),
        ),
      const SizedBox(height: 8),
      FilledButton.tonal(
        onPressed: abrirRealidade,
        child: const Text('Abrir minha realidade'),
      ),
    ],
  );
}
