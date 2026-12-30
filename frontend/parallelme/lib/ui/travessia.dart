import 'dart:math' as math;

import 'package:flutter/material.dart';
import 'package:flutter/services.dart';

import 'travessia_recursos.dart';

part 'travessia_cena.dart';

const _fundo = Color(0xFF080D1B);
const _cabine = Color(0xFF101A2E);
const _texto = Color(0xFFF3F7FF);
const _suave = Color(0xFFB9CAE3);
const _luz = Color(0xFFA5E4FF);
const _memoriaCor = Color(0xFFFFD794);

typedef _Mundo = ({int id, String nome, String hipotese, Color cor, Color luz});
typedef _Lembranca = ({int mundo, String texto});

const _origem = (
  id: 0,
  nome: 'Ponto de origem',
  hipotese: '',
  cor: Color(0xFF878CFF),
  luz: Color(0xFF7DDDFD),
);
const _paletas = [
  (Color(0xFFF07AA7), Color(0xFFFFBD87)),
  (Color(0xFF528FFF), Color(0xFF81F3D2)),
  (Color(0xFFB190FF), Color(0xFF6DE4FF)),
  (Color(0xFFAD8CFF), Color(0xFFF1A7E6)),
];
const _perspectivas = [
  'Que parte desse caminho você poderia experimentar primeiro?',
  'Que pessoas ou lugares levaria com você para essa vida?',
  'O que continuaria importante, mesmo mudando o ponto de partida?',
  'Qual lembrança desse futuro você gostaria de trazer de volta?',
];

/// Owned by the authenticated Home. Worlds and memories stay in that session.
class SessaoTravessia {
  final _mundos = <_Mundo>[_origem];
  final _lembrancas = <_Lembranca>[];
  _Mundo _atual = _origem;
  String _resposta =
      'Eu sou seu Eu Paralelo. O que aconteceria se você tivesse escolhido outro caminho?';
}

class TravessiaTela extends StatefulWidget {
  const TravessiaTela({super.key, required this.sessao});

  final SessaoTravessia sessao;

  @override
  State<TravessiaTela> createState() => _TravessiaTelaState();
}

class _TravessiaTelaState extends State<TravessiaTela>
    with WidgetsBindingObserver {
  final _mensagem = TextEditingController();
  final _focoCena = FocusNode(debugLabel: 'Cena da Travessia');
  final _recursos = RecursosTravessia();
  Offset _olhar = Offset.zero;
  String? _aviso;
  bool _capturando = false;
  bool _temModelo = false;
  bool _preparandoModelo = false;
  bool _pensando = false;

  SessaoTravessia get _sessao => widget.sessao;
  _Mundo get _mundo => _sessao._atual;

  @override
  void initState() {
    super.initState();
    WidgetsBinding.instance.addObserver(this);
  }

  @override
  void didChangeAppLifecycleState(AppLifecycleState estado) {
    if (estado == AppLifecycleState.paused ||
        estado == AppLifecycleState.hidden ||
        estado == AppLifecycleState.detached) {
      _recursos.pararAudio();
    }
  }

  @override
  void dispose() {
    WidgetsBinding.instance.removeObserver(this);
    _recursos.fechar();
    _mensagem.dispose();
    _focoCena.dispose();
    super.dispose();
  }

  void _dizer(String texto) => setState(() => _sessao._resposta = texto);

  void _viajar(_Mundo destino) {
    setState(() {
      _sessao._atual = destino;
      _olhar = Offset.zero;
      _sessao._resposta = destino.id == 0
          ? 'Você voltou à origem. Os portais e as memórias continuam ligados aos lugares de onde surgiram.'
          : 'Você atravessou para “${destino.nome}”. ${_perspectivas[destino.id - 1]}';
    });
  }

  void _ramificar(String hipotese) {
    final assunto = hipotese
        .replaceFirst(RegExp(r'^e se\s+(eu\s+)?', caseSensitive: false), '')
        .replaceFirst(RegExp(r'[?!.]+$'), '')
        .trim();
    if (assunto.isEmpty) {
      _dizer(
        'Complete a pergunta para abrir um portal. Tente “E se eu morasse perto do mar?”.',
      );
      return;
    }
    if (_sessao._mundos.length > _paletas.length) {
      _dizer(
        'Você já abriu quatro destinos. Escolha um portal ou compare os caminhos.',
      );
      return;
    }
    final id = _sessao._mundos.length;
    final cores = _paletas[id - 1];
    final caracteres = assunto.characters;
    final curto = caracteres.length > 58 ? '${caracteres.take(58)}…' : assunto;
    final nome =
        curto.characters.first.toUpperCase() +
        curto.characters.skip(1).toString();
    setState(() {
      _sessao._mundos.add((
        id: id,
        nome: nome,
        hipotese: hipotese,
        cor: cores.$1,
        luz: cores.$2,
      ));
      _sessao._resposta =
          'O portal “$nome” apareceu. Você pode atravessar ou imaginar mais uma possibilidade antes de escolher.';
    });
  }

  void _guardar(String texto) {
    if (texto.isEmpty) {
      _dizer(
        'O que você quer lembrar? Escreva “Guardar memória:” seguido da lembrança.',
      );
      return;
    }
    if (_sessao._lembrancas.length >= 24) {
      _dizer(
        'O diário desta sessão já tem 24 memórias. Você pode revisitar as que guardou.',
      );
      return;
    }
    setState(() {
      _sessao._lembrancas.add((mundo: _mundo.id, texto: texto));
      _sessao._resposta = 'Sua lembrança virou um ponto de luz. Toque nele ou abra o Diário para revisitá-la.';
    });
  }

  void _enviar([String? sugestao]) {
    final entrada = (sugestao ?? _mensagem.text).trim();
    if (entrada.isEmpty) return;
    final texto = entrada.characters.take(260).toString();
    if (sugestao == null) _mensagem.clear();
    FocusScope.of(context).unfocus();
    final chave = _normalizar(texto);
    if (chave == 'e se' || chave.startsWith('e se ')) {
      _ramificar(texto);
    } else if (chave.startsWith('guardar memoria') ||
        chave.startsWith('eu lembro') ||
        chave.startsWith('lembro que')) {
      _guardar(
        texto
            .replaceFirst(
              RegExp(
                r'^(guardar mem[oó]ria|eu lembro(?: que)?|lembro que)\s*[:—-]?\s*',
                caseSensitive: false,
              ),
              '',
            )
            .trim(),
      );
    } else if (chave.startsWith('comparar')) {
      _comparar();
    } else if (chave == 'voltar' || chave.startsWith('voltar a origem')) {
      _viajar(_origem);
    } else if (RegExp(r'^(entrar|atravessar|viajar)\b').hasMatch(chave)) {
      final outros = _sessao._mundos.where((mundo) => mundo.id != _mundo.id);
      final destinos = outros.where(
        (mundo) => chave.contains(_normalizar(mundo.nome)),
      );
      if (destinos.length == 1 || outros.length == 1) {
        _viajar(destinos.length == 1 ? destinos.single : outros.single);
      } else {
        _dizer('Escolha um portal pelo nome ou toque no destino na cena.');
      }
    } else if (_temModelo) {
      _conversarLocal(texto);
    } else {
      _dizer(
        'Posso abrir uma possibilidade com “E se eu…” ou acender uma lembrança com “Guardar memória: …”.',
      );
    }
  }

  String _normalizar(String texto) {
    var resultado = texto.toLowerCase();
    const acentos = {
      'áàãâ': 'a',
      'éê': 'e',
      'í': 'i',
      'óôõ': 'o',
      'úü': 'u',
      'ç': 'c',
    };
    for (final item in acentos.entries) {
      resultado = resultado.replaceAll(RegExp('[${item.key}]'), item.value);
    }
    return resultado;
  }

  Future<void> _conversarLocal(String texto) async {
    if (_pensando) {
      setState(
        () => _aviso = 'O Eu Paralelo ainda está preparando a resposta.',
      );
      return;
    }
    final mundo = _mundo;
    setState(() {
      _pensando = true;
      _aviso = 'Preparando resposta no dispositivo…';
    });
    try {
      final resposta = await _recursos.responder(
        'Você é o Eu Paralelo. Responda em português brasileiro em até duas frases '
        'reflexivas. Não afirme ter executado ações. Mundo: ${mundo.nome}. Mensagem: $texto',
      );
      if (!mounted) return;
      if (_mundo.id == mundo.id &&
          resposta != null &&
          resposta.trim().isNotEmpty) {
        _dizer(resposta.trim());
      }
    } catch (_) {
      if (mounted && _mundo.id == mundo.id) {
        _dizer(
          'O modelo local não conseguiu responder. Você pode continuar pelo diálogo guiado.',
        );
      }
    } finally {
      if (mounted)
        setState(() {
          _pensando = false;
          _aviso = null;
        });
    }
  }

  Future<void> _explicarModelo() async {
    final ativar = await showDialog<bool>(
      context: context,
      builder: (context) => AlertDialog(
        title: const Text('IA no dispositivo'),
        content: const Text(
          'O diálogo guiado funciona por texto sem assinatura. No navegador, '
          'você pode habilitar a conversa livre se já houver um modelo local '
          'compatível disponível no dispositivo.',
        ),
        actions: [
          TextButton(
            onPressed: () => Navigator.pop(context),
            child: const Text('Fechar'),
          ),
          if (!_temModelo)
            FilledButton(
              onPressed: () => Navigator.pop(context, true),
              child: const Text('Verificar modelo local'),
            ),
        ],
      ),
    );
    if (ativar != true || !mounted) return;
    setState(() => _preparandoModelo = true);
    try {
      final pronto = await _recursos.ativarModelo();
      if (mounted)
        setState(() {
          _temModelo = pronto;
          _aviso = pronto
              ? 'Conversa livre ativada nesta sessão da Travessia.'
              : 'Nenhum modelo local pronto neste dispositivo. O diálogo guiado continua disponível.';
        });
    } catch (_) {
      if (mounted)
        setState(() => _aviso = 'O modelo local não pôde ser iniciado.');
    } finally {
      if (mounted) setState(() => _preparandoModelo = false);
    }
  }

  Future<void> _ditar() async {
    if (_capturando) return;
    setState(() {
      _capturando = true;
      _aviso = 'Preparando o reconhecimento no dispositivo…';
    });
    try {
      final texto = await _recursos.ditar();
      if (!mounted) return;
      if (texto != null && texto.trim().isNotEmpty) {
        _mensagem.text = texto.trim().characters.take(260).toString();
        setState(() => _aviso = 'Revise a transcrição e use Enviar.');
      } else {
        setState(
          () => _aviso =
              'Voz local indisponível ou interrompida. Você pode digitar.',
        );
      }
    } catch (_) {
      if (mounted)
        setState(
          () => _aviso =
              'Não foi possível ouvir no dispositivo. Você pode digitar.',
        );
    } finally {
      if (mounted) setState(() => _capturando = false);
    }
  }

  Future<void> _ouvir() async {
    try {
      final iniciou = await _recursos.ouvir(_sessao._resposta);
      if (!iniciou && mounted) {
        setState(
          () => _aviso = 'Nenhuma voz local em português está disponível.',
        );
      }
    } catch (_) {
      if (mounted)
        setState(() => _aviso = 'Não foi possível ler a resposta em voz alta.');
    }
  }

  void _comparar() {
    final destinos = _sessao._mundos.skip(1).toList();
    if (destinos.length < 2) {
      _dizer(
        'Abra dois portais com perguntas “E se…”. Depois você poderá comparar os dois caminhos.',
      );
      return;
    }
    showModalBottomSheet<void>(
      context: context,
      showDragHandle: true,
      builder: (context) => SafeArea(
        child: ListView(
          shrinkWrap: true,
          children: [
            const ListTile(title: Text('Comparar caminhos')),
            for (final m in destinos)
              ListTile(
                leading: Icon(Icons.change_history, color: m.cor),
                title: Text(m.hipotese),
                subtitle: Text(_perspectivas[m.id - 1]),
                trailing: const Icon(Icons.arrow_outward),
                onTap: () {
                  Navigator.pop(context);
                  _viajar(m);
                },
              ),
          ],
        ),
      ),
    );
  }

  void _diario({_Lembranca? lembranca}) {
    final registros = lembranca == null ? _sessao._lembrancas : [lembranca];
    showModalBottomSheet<void>(
      context: context,
      showDragHandle: true,
      builder: (context) => SafeArea(
        child: ListView(
          shrinkWrap: true,
          padding: const EdgeInsets.only(bottom: 12),
          children: [
            ListTile(
              title: Text(
                lembranca == null ? 'Diário da travessia' : 'Memória',
              ),
            ),
            if (registros.isEmpty)
              const ListTile(
                subtitle: Text(
                  'Use “Guardar memória:” seguido da lembrança que você quer revisitar.',
                ),
              ),
            for (final registro in registros.reversed)
              ListTile(
                leading: const Icon(Icons.auto_awesome, color: _memoriaCor),
                title: Text(registro.texto),
                subtitle: Text(_sessao._mundos[registro.mundo].nome),
              ),
          ],
        ),
      ),
    );
  }

  void _mover(Offset delta) => setState(() {
    final nova = _olhar + delta;
    _olhar = Offset(
      nova.dx.clamp(-1.0, 1.0).toDouble(),
      nova.dy.clamp(-1.0, 1.0).toDouble(),
    );
  });

  @override
  Widget build(BuildContext context) {
    final destinos = _sessao._mundos
        .where((mundo) => mundo.id != _mundo.id)
        .toList();
    final lembrancas = _sessao._lembrancas
        .where((registro) => registro.mundo == _mundo.id)
        .toList()
        .reversed
        .take(4)
        .toList();
    final sugestoes = [
      if (_sessao._mundos.length == 1)
        'E se eu morasse perto do mar?'
      else if (_sessao._mundos.length == 2)
        'E se eu mudasse de profissão?'
      else
        'Comparar os caminhos',
      if (_mundo.id == 0)
        'Guardar memória: minha primeira viagem'
      else ...[
        'Guardar memória: o que senti aqui',
        'Voltar à origem',
      ],
    ];
    return Scaffold(
      backgroundColor: _fundo,
      appBar: AppBar(
        title: const Text('Travessia'),
        foregroundColor: _texto,
        backgroundColor: _fundo,
        actions: [
          IconButton(
            tooltip: 'Diário da travessia',
            onPressed: _diario,
            icon: const Icon(Icons.auto_stories_outlined),
          ),
          IconButton(
            tooltip: 'Recentralizar visão',
            onPressed: () => setState(() => _olhar = Offset.zero),
            icon: const Icon(Icons.center_focus_strong_outlined),
          ),
        ],
      ),
      body: SafeArea(
        top: false,
        child: LayoutBuilder(
          builder: (context, area) => ListView(
            keyboardDismissBehavior: ScrollViewKeyboardDismissBehavior.onDrag,
            padding: EdgeInsets.fromLTRB(
              area.maxWidth > 740 ? 26 : 10,
              4,
              area.maxWidth > 740 ? 26 : 10,
              18,
            ),
            children: [
              Center(
                child: ConstrainedBox(
                  constraints: const BoxConstraints(maxWidth: 1120),
                  child: Column(
                    crossAxisAlignment: CrossAxisAlignment.stretch,
                    children: [
                      SizedBox(
                        height: (area.maxHeight * .6)
                            .clamp(290.0, 510.0)
                            .toDouble(),
                        child: _CenaTravessia(
                          mundo: _mundo,
                          destinos: destinos,
                          lembrancas: lembrancas,
                          olhar: _olhar,
                          foco: _focoCena,
                          mover: _mover,
                          viajar: _viajar,
                          revisitar: (registro) => _diario(lembranca: registro),
                        ),
                      ),
                      if (destinos.isNotEmpty)
                        Padding(
                          padding: const EdgeInsets.symmetric(vertical: 8),
                          child: Wrap(
                            alignment: WrapAlignment.center,
                            spacing: 8,
                            runSpacing: 6,
                            children: [
                              for (final destino in destinos)
                                OutlinedButton(
                                  style: OutlinedButton.styleFrom(
                                    foregroundColor: _texto,
                                  ),
                                  onPressed: () => _viajar(destino),
                                  child: Text(
                                    destino.id == 0
                                        ? 'Voltar à origem'
                                        : destino.nome,
                                  ),
                                ),
                            ],
                          ),
                        )
                      else
                        const SizedBox(height: 10),
                      DecoratedBox(
                        decoration: BoxDecoration(
                          color: _cabine,
                          border: Border.all(color: const Color(0xFF2A405E)),
                          borderRadius: BorderRadius.circular(18),
                        ),
                        child: Padding(
                          padding: const EdgeInsets.all(14),
                          child: Column(
                            crossAxisAlignment: CrossAxisAlignment.stretch,
                            children: [
                              Wrap(
                                alignment: WrapAlignment.spaceBetween,
                                crossAxisAlignment: WrapCrossAlignment.center,
                                spacing: 8,
                                children: [
                                  const Text(
                                    'Eu Paralelo',
                                    style: TextStyle(
                                      color: _luz,
                                      fontFamily: 'Orbitron',
                                      fontWeight: FontWeight.bold,
                                    ),
                                  ),
                                  Text(
                                    _temModelo
                                        ? 'Modelo local'
                                        : 'Diálogo guiado',
                                    style: const TextStyle(color: _suave),
                                  ),
                                ],
                              ),
                              const SizedBox(height: 8),
                              Semantics(
                                liveRegion: true,
                                child: Text(
                                  _sessao._resposta,
                                  style: const TextStyle(color: _texto),
                                ),
                              ),
                              const SizedBox(height: 9),
                              Wrap(
                                spacing: 8,
                                runSpacing: 4,
                                children: [
                                  for (final sugestao in sugestoes)
                                    OutlinedButton(
                                      style: OutlinedButton.styleFrom(
                                        foregroundColor: _texto,
                                      ),
                                      onPressed: () => _enviar(sugestao),
                                      child: Text(sugestao),
                                    ),
                                ],
                              ),
                              const SizedBox(height: 6),
                              Row(
                                children: [
                                  Expanded(
                                    child: TextField(
                                      controller: _mensagem,
                                      textInputAction: TextInputAction.send,
                                      onSubmitted: _enviar,
                                      maxLength: 260,
                                      style: const TextStyle(color: _texto),
                                      decoration: const InputDecoration(
                                        labelText: 'Mensagem ao Eu Paralelo',
                                        labelStyle: TextStyle(color: _suave),
                                        counterText: '',
                                      ),
                                    ),
                                  ),
                                  IconButton(
                                    tooltip: _capturando
                                        ? 'Reconhecendo no dispositivo'
                                        : 'Falar pelo microfone',
                                    color: _luz,
                                    onPressed: _capturando ? null : _ditar,
                                    icon: const Icon(Icons.mic_none),
                                  ),
                                  IconButton.filled(
                                    tooltip: 'Enviar mensagem',
                                    onPressed: _enviar,
                                    icon: const Icon(Icons.arrow_upward),
                                  ),
                                ],
                              ),
                              if (_aviso case final String aviso)
                                Semantics(
                                  liveRegion: true,
                                  child: Padding(
                                    padding: const EdgeInsets.only(top: 8),
                                    child: Text(
                                      aviso,
                                      style: const TextStyle(color: _suave),
                                    ),
                                  ),
                                ),
                            ],
                          ),
                        ),
                      ),
                      Wrap(
                        alignment: WrapAlignment.spaceBetween,
                        crossAxisAlignment: WrapCrossAlignment.center,
                        children: [
                          const Text(
                            'Portais e memórias ficam nesta sessão.',
                            style: TextStyle(color: _suave),
                          ),
                          Wrap(
                            children: [
                              TextButton(
                                onPressed: _ouvir,
                                child: const Text('Ouvir resposta'),
                              ),
                              TextButton(
                                onPressed: _preparandoModelo
                                    ? null
                                    : _explicarModelo,
                                child: const Text('Sobre a IA local'),
                              ),
                            ],
                          ),
                        ],
                      ),
                    ],
                  ),
                ),
              ),
            ],
          ),
        ),
      ),
    );
  }
}
