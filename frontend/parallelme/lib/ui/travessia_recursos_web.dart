import 'dart:async';
import 'dart:js_interop';
import 'dart:js_interop_unsafe';

class RecursosTravessia {
  JSObject? _reconhecimento;
  JSObject? _modelo;
  bool _fechado = false;
  bool _falando = false;
  int _falaAtual = 0;

  Future<String?> ditar() async {
    final tipo =
        globalContext['SpeechRecognition'] ??
        globalContext['webkitSpeechRecognition'];
    if (tipo == null) return null;
    final construtor = tipo as JSFunction;
    final instancia = construtor.callAsConstructor<JSObject>();
    if (!instancia.has('processLocally') || !construtor.has('available')) {
      return null;
    }
    final opcoes = JSObject()
      ..['langs'] = ['pt-BR'.toJS].toJS
      ..['processLocally'] = true.toJS;
    final estado = await construtor
        .callMethod<JSPromise<JSString>>('available'.toJS, opcoes)
        .toDart;
    if (estado.toDart != 'available' || _fechado) return null;
    instancia
      ..['processLocally'] = true.toJS
      ..['lang'] = 'pt-BR'.toJS
      ..['interimResults'] = false.toJS;
    final resultado = Completer<String?>();
    void concluir(String? texto) {
      if (!resultado.isCompleted) resultado.complete(texto);
    }

    instancia
      ..['onresult'] = ((JSObject evento) {
        final resultados = evento['results'] as JSArray<JSArray<JSObject>>;
        final alternativa = resultados.toDart.first.toDart.first;
        concluir((alternativa['transcript'] as JSString).toDart);
      }).toJS
      ..['onerror'] = ((JSObject evento) => concluir(null)).toJS
      ..['onend'] = (() => concluir(null)).toJS;
    _reconhecimento = instancia;
    try {
      instancia.callMethod<JSAny?>('start'.toJS);
      return await resultado.future.timeout(
        const Duration(seconds: 16),
        onTimeout: () => null,
      );
    } finally {
      _reconhecimento = null;
      instancia
        ..['onresult'] = null
        ..['onerror'] = null
        ..['onend'] = null;
      instancia.callMethod<JSAny?>('abort'.toJS);
    }
  }

  Future<bool> ouvir(String texto) async {
    final sintetizador = globalContext['speechSynthesis'] as JSObject?;
    final tipo = globalContext['SpeechSynthesisUtterance'] as JSFunction?;
    if (sintetizador == null || tipo == null || _fechado) return false;
    final vozes = sintetizador.callMethod<JSArray<JSObject>>('getVoices'.toJS);
    for (final voz in vozes.toDart) {
      final local = (voz['localService'] as JSBoolean?)?.toDart ?? false;
      final idioma = (voz['lang'] as JSString?)?.toDart ?? '';
      if (!local || !idioma.toLowerCase().startsWith('pt')) continue;
      final id = ++_falaAtual;
      void terminou() {
        if (id == _falaAtual) _falando = false;
      }

      final fala = tipo.callAsConstructor<JSObject>(texto.toJS)
        ..['voice'] = voz
        ..['lang'] = idioma.toJS
        ..['onend'] = terminou.toJS
        ..['onerror'] = ((JSObject _) => terminou()).toJS;
      if (_falando) sintetizador.callMethod<JSAny?>('cancel'.toJS);
      _falando = true;
      sintetizador.callMethod<JSAny?>('speak'.toJS, fala);
      return true;
    }
    return false;
  }

  Future<bool> ativarModelo() async {
    if (_modelo != null) return true;
    final tipo = globalContext['LanguageModel'] as JSObject?;
    if (tipo == null || !tipo.has('availability') || !tipo.has('create'))
      return false;
    final estado = await tipo
        .callMethod<JSPromise<JSString>>('availability'.toJS)
        .toDart;
    if (estado.toDart != 'available' || _fechado) return false;
    final modelo = await tipo
        .callMethod<JSPromise<JSObject>>('create'.toJS)
        .toDart;
    if (_fechado) {
      modelo.callMethod<JSAny?>('destroy'.toJS);
      return false;
    }
    _modelo = modelo;
    return true;
  }

  Future<String?> responder(String texto) async {
    final modelo = _modelo;
    if (modelo == null || _fechado) return null;
    final resposta = await modelo
        .callMethod<JSPromise<JSString>>('prompt'.toJS, texto.toJS)
        .toDart;
    return resposta.toDart;
  }

  void pararAudio() {
    _reconhecimento?.callMethod<JSAny?>('abort'.toJS);
    if (_falando) {
      _falaAtual++;
      _falando = false;
      final sintetizador = globalContext['speechSynthesis'] as JSObject?;
      sintetizador?.callMethod<JSAny?>('cancel'.toJS);
    }
  }

  void fechar() {
    _fechado = true;
    pararAudio();
    _modelo?.callMethod<JSAny?>('destroy'.toJS);
  }
}
