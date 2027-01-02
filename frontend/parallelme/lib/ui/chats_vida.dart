import 'dart:async';

import 'package:flutter/material.dart';

import '../api/parallelme_api.dart';
import '../api/uuid.dart';
import 'cosmos.dart';
import 'decisoes_ui.dart';

Future<Map<String, String>> _participantes(
  ParallelMeApi api,
  String rotaVida,
) async {
  final dados = await api.obter('$rotaVida/participantes');
  return {
    for (final item in lista(dados['participantes']))
      item['usuarioId'] as String: item['nomeExibicao'] as String,
  };
}

class ChatsVidaTela extends StatefulWidget {
  const ChatsVidaTela({
    super.key,
    required this.api,
    required this.rotaVida,
    required this.usuarioId,
  });

  final ParallelMeApi api;
  final String rotaVida;
  final String usuarioId;

  @override
  State<ChatsVidaTela> createState() => _ChatsVidaTelaState();
}

class _ChatsVidaTelaState extends State<ChatsVidaTela> {
  String get _rota => '${widget.rotaVida}/chats';
  int _versao = 0;

  Future<void> _abrir(String id) async {
    await Navigator.of(context).push<void>(
      MaterialPageRoute(
        builder: (_) => _SalaChat(
          api: widget.api,
          rotaVida: widget.rotaVida,
          rota: '$_rota/$id',
          usuarioId: widget.usuarioId,
        ),
      ),
    );
    if (mounted) setState(() => _versao++);
  }

  Future<void> _criar() async {
    final id = await Navigator.of(context).push<String>(
      MaterialPageRoute(
        builder: (_) => _CriarChat(
          api: widget.api,
          rotaVida: widget.rotaVida,
          usuarioId: widget.usuarioId,
        ),
      ),
    );
    if (mounted && id != null) await _abrir(id);
  }

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(
      title: const Text('Chat entre participantes'),
      actions: [
        IconButton(
          tooltip: 'Atualizar chats',
          onPressed: () => setState(() => _versao++),
          icon: const Icon(Icons.refresh_rounded),
        ),
      ],
    ),
    body: ListaPaginada(
      api: widget.api,
      rota: _rota,
      versao: _versao,
      vazia: 'Você ainda não tem chats nesta realidade.',
      cabecalho: [
        Align(
          alignment: Alignment.centerLeft,
          child: FilledButton.icon(
            onPressed: _criar,
            icon: const Icon(Icons.add_comment_outlined),
            label: const Text('Novo chat'),
          ),
        ),
        const SizedBox(height: 16),
      ],
      montar: (itens) => Column(
        children: [
          for (final chat in itens)
            Card(
              child: ListTile(
                leading: Icon(
                  chat['tipo'] == 'GRUPO'
                      ? Icons.groups_outlined
                      : Icons.chat_bubble_outline,
                  color: ciano,
                ),
                title: Text(
                  chat['titulo'] as String? ??
                      chat['interlocutorNome'] as String? ??
                      'Chat direto',
                ),
                subtitle: Text(
                  horarioFormatado(context, chat['atividadeEm'] as String),
                ),
                trailing: (chat['naoLidas'] as int? ?? 0) > 0
                    ? Semantics(
                        label: "${chat['naoLidas']} mensagens não lidas",
                        child: ExcludeSemantics(
                          child: Badge.count(count: chat['naoLidas'] as int),
                        ),
                      )
                    : const Icon(Icons.chevron_right_rounded),
                onTap: () => _abrir(chat['chatId'] as String),
              ),
            ),
        ],
      ),
    ),
  );
}

class _CriarChat extends StatefulWidget {
  const _CriarChat({
    required this.api,
    required this.rotaVida,
    required this.usuarioId,
  });

  final ParallelMeApi api;
  final String rotaVida;
  final String usuarioId;

  @override
  State<_CriarChat> createState() => _CriarChatState();
}

class _CriarChatState extends State<_CriarChat> {
  late var _nomes = _participantes(widget.api, widget.rotaVida);
  final _titulo = TextEditingController();
  final _selecionados = <String>{};
  bool _grupo = false;
  bool _ocupado = false;
  String? _erro;
  String? _chave;
  (bool, String, String)? _pedido;

  @override
  void dispose() {
    _titulo.dispose();
    super.dispose();
  }

  Future<void> _criar() async {
    if (_ocupado) return;
    final titulo = _grupo ? _titulo.text.trim() : '';
    if (_selecionados.isEmpty || (_grupo && titulo.isEmpty)) {
      setState(
        () => _erro = 'Preencha o nome do grupo, se necessário, e escolha os participantes.',
      );
      return;
    }

    final destinatarios = _selecionados.toList()..sort();
    final grupo = _grupo;
    final confirmou = await revisarAcao(
      context,
      titulo: 'Revisar criação do chat',
      item: grupo ? titulo : 'Chat direto',
      efeito: 'Somente os participantes adicionados e com acesso à realidade poderão entrar no chat.',
      confirmar: 'Abrir chat',
      icone: Icons.forum_outlined,
      dados: [('Participantes selecionados', destinatarios.length.toString())],
    );
    if (!confirmou || !mounted || _ocupado) return;
    final pedido = (grupo, titulo, destinatarios.join(','));
    if (pedido != _pedido) {
      _pedido = pedido;
      _chave = novoUuid();
    }

    setState(() {
      _erro = null;
      _ocupado = true;
    });
    try {
      final dados = objeto(
        await widget.api.gravar('POST', '${widget.rotaVida}/chats', {
          'idempotencia': _chave,
          'tipo': grupo ? 'GRUPO' : 'DIRETO',
          'titulo': grupo ? titulo : null,
          'destinatarios': destinatarios,
        }),
      );
      if (mounted) Navigator.pop(context, dados['chatId'] as String);
    } catch (erro) {
      if (mounted) setState(() => _erro = erroVisivel(erro));
    } finally {
      if (mounted) setState(() => _ocupado = false);
    }
  }

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(title: const Text('Novo chat')),
    body: Leitura(
      futuro: _nomes,
      recarregar: () =>
          setState(() => _nomes = _participantes(widget.api, widget.rotaVida)),
      montar: (nomes) => ColunaCentral(
        largura: 720,
        children: [
          SwitchListTile(
            contentPadding: EdgeInsets.zero,
            title: const Text('Criar grupo'),
            subtitle: const Text('Desative para conversar com uma pessoa.'),
            value: _grupo,
            onChanged: _ocupado
                ? null
                : (valor) => setState(() {
                    _grupo = valor;
                    _selecionados.clear();
                  }),
          ),
          if (_grupo)
            TextField(
              controller: _titulo,
              enabled: !_ocupado,
              maxLength: 120,
              decoration: const InputDecoration(labelText: 'Nome do grupo'),
            ),
          const SizedBox(height: 12),
          if (nomes.keys.every((id) => id == widget.usuarioId))
            const Aviso(
              'Convide participantes para a realidade antes de criar um chat.',
            ),
          for (final pessoa in nomes.entries)
            if (pessoa.key != widget.usuarioId)
              CheckboxListTile(
                title: Text(pessoa.value),
                value: _selecionados.contains(pessoa.key),
                onChanged:
                    _ocupado ||
                        (_selecionados.length >= 29 &&
                            !_selecionados.contains(pessoa.key))
                    ? null
                    : (marcada) => setState(() {
                        if (!_grupo) _selecionados.clear();
                        if (marcada == true) {
                          _selecionados.add(pessoa.key);
                        } else {
                          _selecionados.remove(pessoa.key);
                        }
                      }),
              ),
          if (_erro case final String erro) Aviso(erro, erro: true),
          const SizedBox(height: 12),
          AcaoPrincipal(
            'Criar chat',
            ocupado: _ocupado,
            acao: _selecionados.isEmpty ? null : _criar,
          ),
        ],
      ),
    ),
  );
}

class _SalaChat extends StatefulWidget {
  const _SalaChat({
    required this.api,
    required this.rotaVida,
    required this.rota,
    required this.usuarioId,
  });

  final ParallelMeApi api;
  final String rotaVida;
  final String rota;
  final String usuarioId;

  @override
  State<_SalaChat> createState() => _SalaChatState();
}

class _SalaChatState extends State<_SalaChat> with WidgetsBindingObserver {
  static const _pagina = 30;
  final _texto = TextEditingController();
  final _rolagem = ScrollController();
  late Future<(Dados, Map<String, String>)> _dados = _carregar();
  Timer? _timer;
  Dados? _detalheAtual;
  int _cursorNovas = 0;
  int _ultimaLeitura = 0;
  bool _sincronizando = false;
  bool _semAcesso = false;
  bool _falhaSincronizacao = false;

  bool get _salaVisivel =>
      ModalRoute.of(context)?.isCurrent == true &&
      WidgetsBinding.instance.lifecycleState == AppLifecycleState.resumed;
  final _mensagens = <int, Dados>{};
  bool _maisAntigas = false;
  bool _ocupado = false;
  int _leitura = 0;
  String? _erro;
  String? _textoTentado;
  String? _chave;

  String get _rotaMensagens => '${widget.rota}/mensagens';

  @override
  void initState() {
    super.initState();
    WidgetsBinding.instance.addObserver(this);
    _agendarSincronizacao();
  }

  void _agendarSincronizacao() {
    _timer ??= Timer.periodic(
      const Duration(seconds: 12),
      (_) => unawaited(_sincronizar()),
    );
  }

  @override
  void didChangeAppLifecycleState(AppLifecycleState state) {
    if (state == AppLifecycleState.resumed) {
      _agendarSincronizacao();
      unawaited(_sincronizar());
    } else {
      _timer?.cancel();
      _timer = null;
    }
  }

  @override
  void dispose() {
    WidgetsBinding.instance.removeObserver(this);
    _timer?.cancel();
    _rolagem.dispose();
    _texto.dispose();
    super.dispose();
  }

  Future<(Dados, Map<String, String>)> _carregar() async {
    final leitura = ++_leitura;
    _detalheAtual = null;
    final detalhe = await widget.api.obter(widget.rota);
    final nomes = await _participantes(widget.api, widget.rotaVida);
    final mensagens = await widget.api.listar(_rotaMensagens);
    if (mounted && leitura == _leitura) {
      _mensagens.clear();
      _adicionar(mensagens);
      _cursorNovas = mensagens.isEmpty
          ? 0
          : mensagens.first['mensagemId'] as int;
      _maisAntigas = mensagens.length == _pagina;
      _detalheAtual = detalhe;
      WidgetsBinding.instance.addPostFrameCallback((_) {
        if (mounted && leitura == _leitura) {
          unawaited(_sincronizar(buscar: false));
        }
      });
    }
    return (detalhe, nomes);
  }

  void _adicionar(List<Dados> mensagens) {
    for (final mensagem in mensagens) {
      _mensagens[mensagem['mensagemId'] as int] = mensagem;
    }
  }

  bool _tratarAcesso(Object erro) {
    if (erro is! ApiFalha || (erro.status != 403 && erro.status != 404)) {
      return false;
    }
    setState(() {
      _semAcesso = true;
      _detalheAtual = null;
      _mensagens.clear();
      _texto.clear();
      _textoTentado = null;
      _chave = null;
    });
    return true;
  }

  Future<void> _sincronizar({bool buscar = true}) async {
    if (!_salaVisivel || _sincronizando || _ocupado || _detalheAtual == null) {
      return;
    }
    final leitura = _leitura;
    _sincronizando = true;
    try {
      if (buscar) {
        final detalhe = await widget.api.obter(widget.rota);
        if (!mounted ||
            leitura != _leitura ||
            !_salaVisivel ||
            _detalheAtual == null) {
          return;
        }
        if (detalhe['aposMensagemId'] != _detalheAtual!['aposMensagemId']) {
          _atualizar();
          return;
        }
        // Avance só pelas páginas recebidas, pois um envio pode retornar um
        // ID maior antes que mensagens de outros participantes sejam lidas.
        final mensagens = await widget.api.listar(
          '$_rotaMensagens?depoisDe=$_cursorNovas',
        );
        if (!mounted || leitura != _leitura || !_salaVisivel) return;
        setState(() {
          _detalheAtual = detalhe;
          _adicionar(mensagens);
          for (final mensagem in mensagens) {
            final id = mensagem['mensagemId'] as int;
            if (id > _cursorNovas) _cursorNovas = id;
          }
        });
        if (mensagens.length >= _pagina) return;
        await WidgetsBinding.instance.endOfFrame;
        if (!mounted || leitura != _leitura || !_salaVisivel) return;
      }

      final mensagem = _cursorNovas;
      final noFim = !_rolagem.hasClients || _rolagem.offset <= 48;
      if (noFim && mensagem > _ultimaLeitura) {
        await widget.api.gravar('PUT', '${widget.rota}/leitura', {
          'mensagemId': mensagem,
        });
        if (!mounted || leitura != _leitura) return;
        _ultimaLeitura = mensagem;
      }
      if (_falhaSincronizacao) setState(() => _falhaSincronizacao = false);
    } catch (erro) {
      if (mounted && leitura == _leitura && !_tratarAcesso(erro)) {
        if (!_falhaSincronizacao) setState(() => _falhaSincronizacao = true);
      }
    } finally {
      _sincronizando = false;
    }
  }

  void _atualizar() {
    if (_ocupado) return;
    setState(() {
      _erro = null;
      _semAcesso = false;
      _falhaSincronizacao = false;
      _dados = _carregar();
    });
  }

  Future<void> _executar(Future<void> Function() acao) async {
    if (_ocupado) return;
    setState(() {
      _ocupado = true;
      _erro = null;
    });
    try {
      await acao();
    } catch (erro) {
      if (mounted && !_tratarAcesso(erro)) {
        setState(() => _erro = erroVisivel(erro));
      }
    } finally {
      if (mounted) setState(() => _ocupado = false);
    }
  }

  Future<void> _carregarAnteriores(int antes) => _executar(() async {
    final mensagens = await widget.api.listar('$_rotaMensagens?antesDe=$antes');
    if (!mounted) return;
    setState(() {
      _adicionar(mensagens);
      _maisAntigas = mensagens.length == _pagina;
    });
  });

  Future<void> _enviar() async {
    final texto = _texto.text.trim();
    if (texto.isEmpty) return;
    await _executar(() async {
      if (_textoTentado != texto) {
        _textoTentado = texto;
        _chave = novoUuid();
      }
      final mensagem = objeto(
        await widget.api.gravar('POST', _rotaMensagens, {
          'idempotencia': _chave,
          'texto': texto,
        }),
      );
      if (!mounted) return;
      setState(() {
        _adicionar([mensagem]);
        _textoTentado = null;
        _chave = null;
        _texto.clear();
      });
    });
    if (mounted) unawaited(_sincronizar());
  }

  Future<void> _membros() async {
    final saiu = await Navigator.of(context).push<bool>(
      MaterialPageRoute(
        builder: (_) => _MembrosChat(
          api: widget.api,
          rotaVida: widget.rotaVida,
          rota: widget.rota,
          usuarioId: widget.usuarioId,
        ),
      ),
    );
    if (!mounted) return;
    if (saiu == true) {
      Navigator.pop(context);
    } else {
      _atualizar();
    }
  }

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(
      title: const Text('Chat'),
      actions: [
        IconButton(
          tooltip: 'Atualizar mensagens',
          onPressed: _ocupado ? null : _atualizar,
          icon: const Icon(Icons.refresh_rounded),
        ),
        IconButton(
          tooltip: 'Membros do chat',
          onPressed: _ocupado || _semAcesso ? null : _membros,
          icon: const Icon(Icons.groups_outlined),
        ),
      ],
    ),
    body: Leitura(
      futuro: _dados,
      recarregar: _atualizar,
      montar: (dados) {
        if (_semAcesso) {
          return const Center(
            child: Aviso('Você perdeu o acesso a esta conversa.'),
          );
        }
        final (inicial, nomes) = dados;
        final detalhe = _detalheAtual ?? inicial;
        final chat = objeto(detalhe['chat']);
        final membros = (detalhe['membros'] as List).cast<String>();
        final direto = chat['tipo'] == 'DIRETO';
        final outro = membros.where((id) => id != widget.usuarioId).firstOrNull;
        final titulo =
            chat['titulo'] as String? ??
            chat['interlocutorNome'] as String? ??
            nomes[outro] ??
            'Chat direto';
        final ids = _mensagens.keys.toList()..sort((a, b) => b.compareTo(a));
        final encerrado = direto && membros.length < 2;

        return SafeArea(
          top: false,
          child: Center(
            child: ConstrainedBox(
              constraints: const BoxConstraints(maxWidth: 860),
              child: Padding(
                padding: const EdgeInsets.symmetric(horizontal: 16),
                child: Column(
                  children: [
                    ListTile(title: Text(titulo)),
                    if (_erro case final String erro) Aviso(erro, erro: true),
                    if (_falhaSincronizacao)
                      const Aviso(
                        'A atualização das mensagens será tentada novamente.',
                      ),
                    Expanded(
                      child: ids.isEmpty
                          ? const Center(
                              child: Text('Nenhuma mensagem por enquanto.'),
                            )
                          : NotificationListener<ScrollEndNotification>(
                              onNotification: (_) {
                                unawaited(_sincronizar(buscar: false));
                                return false;
                              },
                              child: ListView.builder(
                                controller: _rolagem,
                                reverse: true,
                                itemCount: ids.length + (_maisAntigas ? 1 : 0),
                                itemBuilder: (context, indice) {
                                  if (indice == ids.length) {
                                    return TextButton(
                                      onPressed: _ocupado
                                          ? null
                                          : () => _carregarAnteriores(ids.last),
                                      child: const Text(
                                        'Carregar mensagens anteriores',
                                      ),
                                    );
                                  }
                                  final mensagem = _mensagens[ids[indice]]!;
                                  final autor = mensagem['autorId'] as String;
                                  final eu = autor == widget.usuarioId;
                                  return Align(
                                    alignment: eu
                                        ? Alignment.centerRight
                                        : Alignment.centerLeft,
                                    child: ConstrainedBox(
                                      constraints: const BoxConstraints(
                                        maxWidth: 600,
                                      ),
                                      child: Card(
                                        child: Padding(
                                          padding: const EdgeInsets.all(12),
                                          child: Column(
                                            crossAxisAlignment:
                                                CrossAxisAlignment.start,
                                            mainAxisSize: MainAxisSize.min,
                                            children: [
                                              Text(
                                                eu
                                                    ? 'Você'
                                                    : nomes[autor] ??
                                                          'Participante',
                                                style: Theme.of(context)
                                                    .textTheme
                                                    .labelLarge
                                                    ?.copyWith(
                                                      color: eu
                                                          ? ciano
                                                          : violeta,
                                                    ),
                                              ),
                                              SelectableText(
                                                mensagem['texto'] as String,
                                              ),
                                              Text(
                                                horarioFormatado(
                                                  context,
                                                  mensagem['enviadaEm']
                                                      as String,
                                                ),
                                              ),
                                            ],
                                          ),
                                        ),
                                      ),
                                    ),
                                  );
                                },
                              ),
                            ),
                    ),
                    if (encerrado)
                      const Aviso(
                        'O outro participante saiu deste chat direto.',
                      )
                    else
                      Padding(
                        padding: const EdgeInsets.symmetric(vertical: 8),
                        child: Row(
                          crossAxisAlignment: CrossAxisAlignment.start,
                          children: [
                            Expanded(
                              child: TextField(
                                controller: _texto,
                                enabled: !_ocupado,
                                maxLength: 4000,
                                minLines: 1,
                                maxLines: 4,
                                decoration: const InputDecoration(
                                  labelText: 'Mensagem',
                                ),
                              ),
                            ),
                            const SizedBox(width: 8),
                            ValueListenableBuilder(
                              valueListenable: _texto,
                              builder: (context, valor, _) => IconButton.filled(
                                onPressed: _ocupado || valor.text.trim().isEmpty
                                    ? null
                                    : _enviar,
                                tooltip: 'Enviar mensagem',
                                icon: const Icon(Icons.send_rounded),
                              ),
                            ),
                          ],
                        ),
                      ),
                  ],
                ),
              ),
            ),
          ),
        );
      },
    ),
  );
}

class _MembrosChat extends StatefulWidget {
  const _MembrosChat({
    required this.api,
    required this.rotaVida,
    required this.rota,
    required this.usuarioId,
  });

  final ParallelMeApi api;
  final String rotaVida;
  final String rota;
  final String usuarioId;

  @override
  State<_MembrosChat> createState() => _MembrosChatState();
}

class _MembrosChatState extends State<_MembrosChat> {
  late Future<(Dados, Map<String, String>)> _dados = _carregar();
  bool _ocupado = false;
  String? _erro;

  Future<(Dados, Map<String, String>)> _carregar() async {
    final detalhe = await widget.api.obter(widget.rota);
    final nomes = await _participantes(widget.api, widget.rotaVida);
    return (detalhe, nomes);
  }

  void _atualizar() => setState(() => _dados = _carregar());

  Future<void> _alterar(String id, {required bool incluir}) async {
    if (_ocupado) return;
    setState(() {
      _ocupado = true;
      _erro = null;
    });
    try {
      await widget.api.gravar('PUT', '${widget.rota}/membros/$id', {
        'incluir': incluir,
      });
      if (mounted) _atualizar();
    } catch (erro) {
      if (mounted) setState(() => _erro = erroVisivel(erro));
    } finally {
      if (mounted) setState(() => _ocupado = false);
    }
  }

  Future<void> _selecionar(Map<String, String> disponiveis) async {
    final id = await Navigator.of(context).push<String>(
      MaterialPageRoute(
        builder: (_) => _AdicionarMembro(disponiveis: disponiveis),
      ),
    );
    if (!mounted || id == null || _ocupado) return;
    final confirmou = await revisarAcao(
      context,
      titulo: 'Revisar inclusão no chat',
      item: disponiveis[id] ?? 'Participante selecionado',
      efeito: 'A pessoa receberá acesso ao chat conforme as permissões da realidade.',
      confirmar: 'Adicionar ao chat',
      icone: Icons.person_add_alt,
    );
    if (confirmou && mounted) await _alterar(id, incluir: true);
  }

  Future<void> _remover(String id, String nome) async {
    final confirmou = await revisarAcao(
      context,
      titulo: 'Revisar remoção da pessoa',
      item: nome,
      efeito: 'A pessoa perderá o acesso ao chat.',
      confirmar: 'Remover',
      icone: Icons.person_remove_outlined,
    );
    if (mounted && confirmou) await _alterar(id, incluir: false);
  }

  Future<void> _sair() async {
    if (_ocupado) return;
    final confirmou = await revisarAcao(
      context,
      titulo: 'Sair do chat',
      item: 'Chat atual',
      efeito: 'Se voltar a um grupo, você verá apenas as mensagens posteriores ao seu retorno.',
      confirmar: 'Sair do chat',
      icone: Icons.exit_to_app_rounded,
    );
    if (!mounted || !confirmou || _ocupado) return;
    setState(() {
      _ocupado = true;
      _erro = null;
    });
    try {
      await widget.api.excluir('${widget.rota}/membros/eu');
      if (mounted) Navigator.pop(context, true);
    } catch (erro) {
      if (mounted) setState(() => _erro = erroVisivel(erro));
    } finally {
      if (mounted) setState(() => _ocupado = false);
    }
  }

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(title: const Text('Membros do chat')),
    body: Leitura(
      futuro: _dados,
      recarregar: _atualizar,
      montar: (dados) {
        final (detalhe, nomes) = dados;
        final chat = objeto(detalhe['chat']);
        final administrador = chat['administradorId'] as String?;
        final membros = (detalhe['membros'] as List).cast<String>().toSet();
        final gerencia =
            chat['tipo'] == 'GRUPO' && administrador == widget.usuarioId;
        final disponiveis = {
          for (final item in nomes.entries)
            if (!membros.contains(item.key)) item.key: item.value,
        };

        return ColunaCentral(
          largura: 720,
          children: [
            if (_erro case final String erro) Aviso(erro, erro: true),
            if (gerencia)
              Align(
                alignment: Alignment.centerLeft,
                child: FilledButton.icon(
                  onPressed:
                      _ocupado || membros.length >= 30 || disponiveis.isEmpty
                      ? null
                      : () => _selecionar(disponiveis),
                  icon: const Icon(Icons.person_add_alt_1_outlined),
                  label: const Text('Adicionar membro'),
                ),
              ),
            for (final id in membros)
              ListTile(
                leading: const Icon(Icons.person_outline),
                title: Text(
                  id == widget.usuarioId ? 'Você' : nomes[id] ?? 'Participante',
                ),
                subtitle: id == administrador
                    ? const Text('Administra o grupo')
                    : null,
                trailing: gerencia && id != widget.usuarioId
                    ? IconButton(
                        onPressed: _ocupado
                            ? null
                            : () => _remover(id, nomes[id] ?? 'participante'),
                        tooltip: 'Remover ${nomes[id] ?? 'participante'}',
                        icon: const Icon(Icons.person_remove_outlined),
                      )
                    : null,
              ),
            const SizedBox(height: 12),
            Align(
              alignment: Alignment.centerLeft,
              child: OutlinedButton(
                onPressed: _ocupado ? null : _sair,
                child: const Text('Sair do chat'),
              ),
            ),
          ],
        );
      },
    ),
  );
}

class _AdicionarMembro extends StatelessWidget {
  const _AdicionarMembro({required this.disponiveis});

  final Map<String, String> disponiveis;

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(title: const Text('Adicionar membro ao grupo')),
    body: ColunaCentral(
      largura: 720,
      children: [
        const Aviso('O novo membro verá as mensagens enviadas após a entrada.'),
        for (final pessoa in disponiveis.entries)
          Card(
            child: ListTile(
              leading: const Icon(Icons.person_add_alt_1_outlined),
              title: Text(pessoa.value),
              onTap: () => Navigator.pop(context, pessoa.key),
            ),
          ),
      ],
    ),
  );
}
