import 'dart:async';

import 'package:flutter/foundation.dart';
import 'package:flutter/material.dart';
import 'package:flutter_tts/flutter_tts.dart';
import 'package:speech_to_text/speech_to_text.dart';

import 'cosmos.dart';

bool get vozConversaDisponivel =>
    kIsWeb ||
    defaultTargetPlatform == TargetPlatform.android ||
    defaultTargetPlatform == TargetPlatform.iOS;

enum _EtapaVoz {
  pronta('Pronto para ouvir'),
  iniciando('Abrindo microfone'),
  ouvindo('Ouvindo você'),
  enviando('O Eu Paralelo está preparando a resposta'),
  falando('Eu Paralelo está falando');

  const _EtapaVoz(this.rotulo);
  final String rotulo;
}

class VozConversaTela extends StatefulWidget {
  const VozConversaTela({
    super.key,
    required this.modo,
    required this.responder,
  });

  final String modo;
  final Future<String> Function(String) responder;

  @override
  State<VozConversaTela> createState() => _VozConversaTelaState();
}

class _VozConversaTelaState extends State<VozConversaTela>
    with WidgetsBindingObserver {
  final _microfone = SpeechToText();
  final _voz = FlutterTts();
  final _transcricao = TextEditingController();
  _EtapaVoz _etapa = _EtapaVoz.pronta;
  String? _resposta;
  String? _erro;
  Timer? _fimFala;
  bool _continuar = false;
  int _turno = 0;

  @override
  void initState() {
    super.initState();
    WidgetsBinding.instance.addObserver(this);
  }

  bool _ativo(int turno) => mounted && turno == _turno;

  Future<void> _ouvir() async {
    if (_etapa != _EtapaVoz.pronta) return;
    final turno = ++_turno;
    setState(() {
      _etapa = _EtapaVoz.iniciando;
      _erro = null;
      _transcricao.clear();
    });
    try {
      final autorizado = await _microfone.initialize();
      if (!_ativo(turno)) return;
      if (!autorizado) {
        _falhou(
          'Permita o microfone e o reconhecimento de fala para usar a voz.',
        );
        return;
      }
      _microfone.errorListener = (erro) {
        if (_ativo(turno) && _etapa == _EtapaVoz.ouvindo) {
          final mensagem = switch (erro.errorMsg) {
            'error_no_match' || 'error_speech_timeout' => 'Não consegui ouvir uma frase. Tente falar mais perto do microfone.',
            _ => 'O reconhecimento de voz está indisponível neste aparelho.',
          };
          _falhou(mensagem);
        }
      };
      _microfone.statusListener = (status) {
        if (status == SpeechToText.doneStatus &&
            _ativo(turno) &&
            _etapa == _EtapaVoz.ouvindo) {
          _concluirAposResultado(turno);
        }
      };
      setState(() => _etapa = _EtapaVoz.ouvindo);
      await _microfone.listen(
        onResult: (resultado) {
          if (!_ativo(turno) || _etapa != _EtapaVoz.ouvindo) return;
          final texto = resultado.recognizedWords.trim();
          _transcricao.text = texto.length > 4000
              ? texto.substring(0, 4000)
              : texto;
          if (resultado.finalResult && _transcricao.text.isNotEmpty) {
            unawaited(_enviar());
          }
        },
        listenOptions: SpeechListenOptions(
          localeId: kIsWeb ? 'pt-BR' : 'pt_BR',
          listenFor: const Duration(seconds: 40),
          pauseFor: const Duration(milliseconds: 1600),
          partialResults: true,
          cancelOnError: true,
          listenMode: ListenMode.dictation,
        ),
      );
    } catch (_) {
      if (_ativo(turno)) {
        _falhou('Não foi possível iniciar o reconhecimento de voz.');
      }
    }
  }

  void _concluirAposResultado(int turno) {
    _fimFala?.cancel();
    _fimFala = Timer(const Duration(milliseconds: 700), () {
      if (!_ativo(turno) || _etapa != _EtapaVoz.ouvindo) return;
      if (_transcricao.text.trim().isEmpty) {
        _falhou('Nenhuma fala foi reconhecida.');
      } else {
        unawaited(_enviar());
      }
    });
  }

  Future<void> _concluirFala() async {
    final turno = _turno;
    try {
      await _microfone.stop();
      if (_ativo(turno) && _etapa == _EtapaVoz.ouvindo) {
        _concluirAposResultado(turno);
      }
    } catch (_) {
      if (_ativo(turno)) _falhou('Não foi possível concluir a captura de voz.');
    }
  }

  Future<void> _enviar() async {
    if (_etapa != _EtapaVoz.ouvindo && _etapa != _EtapaVoz.pronta) return;
    final texto = _transcricao.text.trim();
    if (texto.isEmpty || texto.length > 4000) return;
    final turno = ++_turno;
    _fimFala?.cancel();
    setState(() {
      _etapa = _EtapaVoz.enviando;
      _erro = null;
    });
    try {
      await _pararMicrofone();
      if (!_ativo(turno)) return;
      final resposta = await widget.responder(texto);
      if (!_ativo(turno)) return;
      setState(() => _resposta = resposta);
      await _ler(resposta, turno);
      if (_ativo(turno) && _continuar && _erro == null) await _ouvir();
    } catch (erro) {
      if (_ativo(turno)) _falhou(erroVisivel(erro));
    }
  }

  Future<void> _ler(String resposta, int turno) async {
    if (!_ativo(turno)) return;
    setState(() => _etapa = _EtapaVoz.falando);
    try {
      await _voz.awaitSpeakCompletion(true);
      await _voz.setLanguage('pt-BR');
      if (!_ativo(turno)) return;
      final retorno = await _voz.speak(resposta);
      if (!_ativo(turno)) return;
      if (retorno != 1) {
        _falhou(
          'A resposta está disponível em texto. A voz do aparelho está indisponível.',
        );
      } else {
        setState(() => _etapa = _EtapaVoz.pronta);
      }
    } catch (_) {
      if (_ativo(turno)) {
        _falhou('Não foi possível ler a resposta em voz alta.');
      }
    }
  }

  void _falhou(String mensagem) {
    _fimFala?.cancel();
    setState(() {
      _erro = mensagem;
      _continuar = false;
      _etapa = _EtapaVoz.pronta;
    });
  }

  Future<void> _pararMicrofone() async {
    try {
      await _microfone.cancel();
    } catch (_) {
      // A sessão também pode ter terminado pelo sistema.
    }
  }

  Future<void> _pararVoz() async {
    try {
      await _voz.stop();
    } catch (_) {
      // A voz pode já estar desligada.
    }
  }

  void _pausar() {
    _turno++;
    _fimFala?.cancel();
    unawaited(_pararMicrofone());
    unawaited(_pararVoz());
    if (mounted) {
      setState(() {
        _continuar = false;
        _etapa = _EtapaVoz.pronta;
      });
    }
  }

  @override
  void didChangeAppLifecycleState(AppLifecycleState state) {
    if (state == AppLifecycleState.paused ||
        state == AppLifecycleState.hidden ||
        state == AppLifecycleState.detached) {
      _pausar();
    }
  }

  @override
  void dispose() {
    WidgetsBinding.instance.removeObserver(this);
    _turno++;
    _fimFala?.cancel();
    _microfone.errorListener = null;
    _microfone.statusListener = null;
    unawaited(_pararMicrofone());
    unawaited(_pararVoz());
    _transcricao.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) {
    final cores = Theme.of(context).colorScheme;
    final pronta = _etapa == _EtapaVoz.pronta;
    return Scaffold(
      appBar: AppBar(title: const Text('Conversar por voz')),
      body: ColunaCentral(
        largura: 640,
        children: [
          Card(
            color: cores.primaryContainer.withValues(alpha: .25),
            child: Padding(
              padding: const EdgeInsets.all(20),
              child: Column(
                children: [
                  Icon(
                    _etapa == _EtapaVoz.falando
                        ? Icons.graphic_eq_rounded
                        : Icons.mic_none_rounded,
                    size: 46,
                    color: cores.primary,
                  ),
                  const SizedBox(height: 10),
                  Text(
                    widget.modo,
                    style: Theme.of(context).textTheme.labelLarge,
                  ),
                  const SizedBox(height: 6),
                  Semantics(
                    liveRegion: true,
                    child: Text(_etapa.rotulo, textAlign: TextAlign.center),
                  ),
                ],
              ),
            ),
          ),
          const SizedBox(height: 12),
          const Text(
            'A fala é transcrita pelo serviço de voz do aparelho ou navegador, que pode usar internet. O texto fica na conversa.',
          ),
          if (!kIsWeb)
            SwitchListTile(
              contentPadding: EdgeInsets.zero,
              title: const Text('Continuar ouvindo após cada resposta'),
              subtitle: const Text(
                'O microfone reabre enquanto esta tela estiver ativa.',
              ),
              value: _continuar,
              onChanged: (valor) => setState(() => _continuar = valor),
            ),
          const SizedBox(height: 12),
          TextField(
            controller: _transcricao,
            readOnly: !pronta,
            minLines: 1,
            maxLines: 4,
            maxLength: pronta ? 4000 : null,
            decoration: const InputDecoration(labelText: 'Sua fala'),
          ),
          const SizedBox(height: 12),
          Wrap(
            spacing: 8,
            runSpacing: 8,
            children: [
              if (pronta)
                FilledButton.icon(
                  onPressed: _ouvir,
                  icon: const Icon(Icons.mic_rounded),
                  label: const Text('Falar'),
                ),
              if (_etapa == _EtapaVoz.ouvindo)
                FilledButton.icon(
                  onPressed: _concluirFala,
                  icon: const Icon(Icons.check_rounded),
                  label: const Text('Concluir fala'),
                ),
              if (!pronta)
                OutlinedButton(
                  onPressed: _pausar,
                  child: Text(
                    _etapa == _EtapaVoz.enviando ? 'Pausar voz' : 'Pausar',
                  ),
                ),
              if (pronta)
                ValueListenableBuilder(
                  valueListenable: _transcricao,
                  builder: (_, valor, _) => TextButton(
                    onPressed: valor.text.trim().isEmpty ? null : _enviar,
                    child: const Text('Enviar texto'),
                  ),
                ),
            ],
          ),
          if (_erro case final String erro) ...[
            const SizedBox(height: 12),
            Aviso(erro, erro: true),
          ],
          if (_resposta case final String resposta) ...[
            const SizedBox(height: 18),
            Text('Eu Paralelo', style: Theme.of(context).textTheme.titleMedium),
            const SizedBox(height: 6),
            SelectableText(resposta),
            Align(
              alignment: Alignment.centerLeft,
              child: TextButton.icon(
                onPressed: pronta ? () => _ler(resposta, ++_turno) : null,
                icon: const Icon(Icons.volume_up_outlined),
                label: const Text('Ouvir novamente'),
              ),
            ),
          ],
        ],
      ),
    );
  }
}
