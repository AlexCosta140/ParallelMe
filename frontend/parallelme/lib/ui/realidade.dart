import 'package:flutter/material.dart';

import '../api/parallelme_api.dart';
import 'arquivos_realidade.dart';
import 'atlas.dart';
import 'avatares_privados.dart';
import 'bifurcacoes.dart';
import 'capa_realidade.dart';
import 'chats_vida.dart';
import 'configuracoes_vida.dart';
import 'conversas.dart';
import 'cosmos.dart';
import 'editor_vida.dart';
import 'linha_tempo.dart';
import 'participantes.dart';
import 'pesquisa_vida.dart';
import 'registros_vida.dart';

class RealidadeTela extends StatefulWidget {
  const RealidadeTela({
    super.key,
    required this.api,
    required this.vidaId,
    required this.usuarioId,
    this.atlas = false,
  });

  final ParallelMeApi api;
  final String vidaId;
  final String usuarioId;
  final bool atlas;

  @override
  State<RealidadeTela> createState() => _RealidadeTelaState();
}

class _RealidadeTelaState extends State<RealidadeTela> {
  String get _rota => 'api/vidas/${widget.vidaId}';
  late Future<Dados> _inicio = _carregar();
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

  void _registros(
    TipoRegistro tipo,
    Dados dados, {
    required bool edita,
    required bool gerenciaCategorias,
  }) => Navigator.of(context).push<void>(
    MaterialPageRoute(
      builder: (_) => RegistrosTela(
        api: widget.api,
        tipo: tipo,
        rota: '$_rota/${tipo.rota}',
        usuarioId: widget.usuarioId,
        edita: edita,
        gerenciaCategorias: gerenciaCategorias,
        categorias: lista(dados[tipo.categoriasIniciais] ?? []),
      ),
    ),
  );

  void _conversas(Dados vida, bool edita) => Navigator.of(context).push<void>(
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

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(title: const Text('Realidade')),
    body: Leitura(
      futuro: _inicio,
      recarregar: () => setState(() => _inicio = _carregar()),
      montar: (dados) {
        final vida = objeto(dados['vida']);
        final ativa = vida['statusVida'] == 1;
        final proprietaria = vida['souProprietario'] == true;
        final edita = ativa && (vida['meuPapel'] == 1 || vida['meuPapel'] == 2);
        final descricao = vida['descricao'] as String?;
        final portas = [
          for (final tipo in TipoRegistro.values)
            (
              icone: tipo.icone,
              cor: tipo == TipoRegistro.historia ? ciano : violeta,
              titulo: tipo == TipoRegistro.historia ? 'Histórias' : 'Memórias',
              abrir: () => _registros(
                tipo,
                dados,
                edita: edita,
                gerenciaCategorias: proprietaria && ativa,
              ),
            ),
          (
            icone: Icons.forum_outlined,
            cor: widget.atlas ? const Color(0xFFF4BB92) : violeta,
            titulo: 'Conversas com IA',
            abrir: () => _conversas(vida, edita),
          ),
        ];
        return ColunaCentral(
          children: [
            if (vida['imagemCapaUrl'] != null)
              CapaRealidade(
                key: ValueKey(vida['versaoRegistro']),
                api: widget.api,
                rotaVida: _rota,
                altura: 240,
              ),
            if (widget.atlas)
              MolduraAtlas(
                cor: corVida(vida['cor']),
                semente: widget.vidaId,
                centro: .37,
                child: Padding(
                  padding: const EdgeInsets.fromLTRB(22, 38, 22, 42),
                  child: Column(
                    children: [
                      Icon(
                        iconeVida(vida['icone']),
                        color: Colors.white,
                        size: 54,
                      ),
                      const SizedBox(height: 27),
                      Text(
                        vida['nome'] as String,
                        textAlign: TextAlign.center,
                        style: Theme.of(context).textTheme.headlineMedium
                            ?.copyWith(color: Colors.white),
                      ),
                      if (descricao != null && descricao.isNotEmpty) ...[
                        const SizedBox(height: 12),
                        Text(
                          descricao,
                          textAlign: TextAlign.center,
                          style: const TextStyle(color: Color(0xFFDBE7F8)),
                        ),
                      ],
                    ],
                  ),
                ),
              )
            else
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
            if (!ativa)
              const Aviso('Esta realidade está inativa.')
            else if (widget.atlas)
              Padding(
                padding: const EdgeInsets.only(bottom: 18),
                child: LayoutBuilder(
                  builder: (context, area) {
                    final colunas = area.maxWidth >= 570 ? 3 : 1;
                    final largura =
                        (area.maxWidth - (colunas - 1) * 12) / colunas;
                    return Wrap(
                      spacing: 12,
                      runSpacing: 12,
                      children: [
                        for (final porta in portas)
                          SizedBox(
                            width: largura,
                            child: PortaAtlas(
                              icone: porta.icone,
                              cor: porta.cor,
                              titulo: porta.titulo,
                              abrir: porta.abrir,
                            ),
                          ),
                      ],
                    );
                  },
                ),
              )
            else
              for (final porta in portas)
                Padding(
                  padding: const EdgeInsets.only(bottom: 14),
                  child: Card(
                    child: ListTile(
                      contentPadding: const EdgeInsets.symmetric(
                        horizontal: 24,
                        vertical: 12,
                      ),
                      leading: Icon(porta.icone, color: porta.cor),
                      title: Text(porta.titulo),
                      trailing: const Icon(Icons.chevron_right_rounded),
                      onTap: porta.abrir,
                    ),
                  ),
                ),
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
                        leading: const Icon(
                          Icons.groups_outlined,
                          color: ciano,
                        ),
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
                          leading: const Icon(
                            Icons.settings_outlined,
                            color: ciano,
                          ),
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
                          leading: const Icon(
                            Icons.search_rounded,
                            color: ciano,
                          ),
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
                        leading: const Icon(
                          Icons.timeline_rounded,
                          color: ciano,
                        ),
                        title: const Text('Linha do tempo'),
                        trailing: const Icon(Icons.chevron_right_rounded),
                        onTap: () => Navigator.of(context).push<void>(
                          MaterialPageRoute(
                            builder: (_) => LinhaTempoTela(
                              api: widget.api,
                              rotaVida: _rota,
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
                        leading: const Icon(
                          Icons.alt_route_rounded,
                          color: ciano,
                        ),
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
