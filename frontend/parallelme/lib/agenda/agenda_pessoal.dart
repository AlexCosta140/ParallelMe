import 'dart:async';
import 'dart:convert';

import 'package:flutter/widgets.dart';
import 'package:shared_preferences/shared_preferences.dart';

import '../api/parallelme_api.dart';
import 'agenda_modelo.dart';
import 'agenda_notificacoes.dart';

class AgendaPessoal extends ChangeNotifier with WidgetsBindingObserver {
  AgendaPessoal(this._api, this.notificacoes) {
    _api.addListener(_sessaoMudou);
    WidgetsBinding.instance.addObserver(this);
    unawaited(notificacoes.iniciar().catchError((Object _) {}));
    _sessaoMudou();
  }

  static const _rota = 'api/agenda-pessoal';
  static const _chaveConta = 'parallelme.agenda.conta';
  final ParallelMeApi _api;
  final AgendaNotificacoes notificacoes;
  final _preferencias = SharedPreferencesAsync();
  final _itens = <String, ItemAgenda>{};
  final _vistas = <String, DateTime>{};
  final _aEnviar = <String, String>{};
  Future<void> _fila = Future<void>.value();
  String? _usuario;
  bool _descartada = false;
  bool _carregando = false;
  bool _carregada = false;
  bool _avisos = false;
  Object? _erro;
  String? _erroAvisos;
  Timer? _relogio;
  Timer? _dia;
  DateTime? _proximoAviso;
  List<OcorrenciaAgenda> _pendentes = [];
  List<OcorrenciaAgenda> _futuras = [];

  bool get carregando => _carregando;
  bool get carregada => _carregada;
  bool get avisos => _avisos;
  Object? get erro => _erro;
  String? get erroAvisos => _erroAvisos;
  DateTime? get proximoAviso => _proximoAviso;
  bool get possuiConfirmacaoLocal => _aEnviar.isNotEmpty;
  List<ItemAgenda> get itens => List.unmodifiable(_itens.values);
  List<OcorrenciaAgenda> get pendentes => List.unmodifiable(_pendentes);
  List<OcorrenciaAgenda> get futuras => List.unmodifiable(_futuras);

  List<OcorrenciaAgenda> get vistas {
    final registros = {
      ..._vistas,
      for (final chave in _aEnviar.keys) chave: DateTime.now(),
    };
    final ordenados = registros.entries.toList()
      ..sort((a, b) => b.value.compareTo(a.value));
    return [
      for (final registro in ordenados)
        if (_itens[registro.key.split('/').first] case final ItemAgenda item)
          OcorrenciaAgenda(item, DateTime.parse(registro.key.split('/').last)),
    ];
  }

  void _sessaoMudou() {
    final anterior = _usuario;
    final usuario = _api.usuarioId;
    if (usuario == anterior) return;
    _usuario = usuario;
    _relogio?.cancel();
    _dia?.cancel();
    _itens.clear();
    _vistas.clear();
    _aEnviar.clear();
    _pendentes = [];
    _futuras = [];
    _avisos = false;
    _carregando = false;
    _carregada = false;
    _proximoAviso = null;
    _erro = null;
    _erroAvisos = null;
    if (usuario == null) {
      unawaited(
        _enfileirar(() async {
          try {
            await notificacoes.cancelar();
          } catch (_) {
            // O app tenta limpar a fila novamente na próxima troca de conta.
          }
          await _preferencias.remove(_chaveConta);
        }).catchError((Object _) {}),
      );
      return;
    }
    unawaited(
      _enfileirar(() async {
        if (!_ativa(usuario)) return;
        try {
          final donoDaFila = await _preferencias.getString(_chaveConta);
          if (donoDaFila != usuario) {
            await notificacoes.cancelar();
            await _preferencias.setString(_chaveConta, usuario);
          }
          final ligada =
              await _preferencias.getBool('$_chaveConta.$usuario.avisos') ??
              false;
          final salvo = await _preferencias.getString(
            '$_chaveConta.$usuario.vistas',
          );
          if (!_ativa(usuario)) return;
          _avisos = ligada;
          if (salvo != null) {
            _aEnviar.addAll(Map<String, String>.from(jsonDecode(salvo) as Map));
          }
        } catch (_) {
          if (!_ativa(usuario)) return;
          _erroAvisos =
              'Não foi possível ler as preferências de aviso deste aparelho.';
        }
        await _sincronizar(usuario);
      }).catchError((Object _) {}),
    );
  }

  bool _ativa(String usuario) => !_descartada && _usuario == usuario;

  Future<void> _enfileirar(Future<void> Function() executar) {
    final tarefa = _fila.then((_) => executar());
    _fila = tarefa.catchError((Object _) {});
    return tarefa;
  }

  String get _contaAtiva =>
      _usuario ??
      (throw const ApiFalha('Entre na sua conta para abrir a agenda.'));

  Future<void> sincronizar() {
    final usuario = _usuario;
    return usuario == null
        ? Future.value()
        : _enfileirar(() => _sincronizar(usuario));
  }

  Future<void> _sincronizar(String usuario) async {
    if (!_ativa(usuario)) return;
    _carregando = true;
    _notificar();
    try {
      await _enviarVistas(usuario);
      if (!_ativa(usuario)) return;
      final dados = await _api.obter(_rota);
      final itens = lista(dados['itens']).map(ItemAgenda.new);
      final vistas = lista(dados['vistas']);
      if (!_ativa(usuario)) return;
      _itens
        ..clear()
        ..addEntries(itens.map((i) => MapEntry(i.id, i)));
      _vistas
        ..clear()
        ..addEntries(
          vistas.map(
            (vista) => MapEntry(
              "${vista['itemAgendaId']}/${vista['dia']}",
              DateTime.parse(vista['vistoEm'] as String),
            ),
          ),
        );
      _carregada = true;
      _erro = null;
    } catch (erro) {
      if (_ativa(usuario)) _erro = erro;
    } finally {
      if (_ativa(usuario)) {
        _carregando = false;
        _armarSincronizacaoDiaria();
        await _planejar(usuario);
      }
    }
  }

  Future<void> _enviarVistas(String usuario) async {
    for (final vista in _aEnviar.entries.toList()) {
      if (!_ativa(usuario)) return;
      final [id, dia] = vista.key.split('/');
      try {
        await _api.gravar('PUT', '$_rota/$id/ocorrencias/$dia/visto', {
          'serie': vista.value,
        });
        if (_ativa(usuario)) _vistas[vista.key] = DateTime.now();
      } on ApiFalha catch (erro) {
        if (erro.status != 400 && erro.status != 404 && erro.status != 409) {
          rethrow;
        }
      }
      if (!_ativa(usuario)) return;
      _aEnviar.remove(vista.key);
      await _salvarFila(usuario);
    }
  }

  Future<void> _salvarFila(String usuario) => _preferencias.setString(
    '$_chaveConta.$usuario.vistas',
    jsonEncode(_aEnviar),
  );

  Future<void> _comConta(Future<void> Function(String usuario) executar) {
    final usuario = _contaAtiva;
    return _enfileirar(() async {
      if (!_ativa(usuario)) {
        throw const ApiFalha('Entre novamente na sua conta.');
      }
      await executar(usuario);
    });
  }

  Future<void> gravar(String novoId, ItemAgenda? anterior, Dados dados) =>
      _comConta((usuario) async {
        final editando = anterior != null;
        final atual = ItemAgenda(
          objeto(
            await _api.gravar(
              editando ? 'PUT' : 'POST',
              editando ? '$_rota/${anterior.id}' : _rota,
              {
                if (editando) 'versao': anterior.versao else 'id': novoId,
                'dados': dados,
              },
            ),
          ),
        );
        if (!_ativa(usuario)) return;
        if (anterior != null && atual.serie != anterior.serie) {
          await _removerVistas(usuario, atual.id);
        }
        if (!_ativa(usuario)) return;
        _itens[atual.id] = atual;
        await _planejar(usuario);
      });

  Future<void> excluir(ItemAgenda item) => _comConta((usuario) async {
    await _api.excluir('$_rota/${item.id}', versao: item.versao);
    if (!_ativa(usuario)) return;
    _itens.remove(item.id);
    await _removerVistas(usuario, item.id);
    await _planejar(usuario);
  });

  Future<void> _removerVistas(String usuario, String id) async {
    _vistas.removeWhere((chave, _) => chave.startsWith('$id/'));
    _aEnviar.removeWhere((chave, _) => chave.startsWith('$id/'));
    try {
      await _salvarFila(usuario);
    } catch (_) {
      // O servidor invalida as confirmações locais de uma série antiga.
    }
  }

  Future<void> marcarVista(OcorrenciaAgenda ocorrencia) =>
      _comConta((usuario) async {
        if (_itens[ocorrencia.item.id]?.serie != ocorrencia.item.serie ||
            _vistas.containsKey(ocorrencia.chave) ||
            _aEnviar.containsKey(ocorrencia.chave)) {
          return;
        }
        _aEnviar[ocorrencia.chave] = ocorrencia.item.serie;
        try {
          await _salvarFila(usuario);
        } catch (_) {
          if (_ativa(usuario)) _aEnviar.remove(ocorrencia.chave);
          rethrow;
        }
        if (!_ativa(usuario)) return;
        await _planejar(usuario);
        await _sincronizar(usuario);
      });

  Future<void> mudarAvisos(bool ligar) {
    final usuario = _contaAtiva;
    // Preserva o gesto de clique exigido pelo navegador para pedir permissão.
    final permissao = ligar
        ? notificacoes.autorizar().catchError((Object _) => false)
        : Future.value(true);
    return _comConta((_) async {
      if (!await permissao) {
        throw const ApiFalha(
          'Permita as notificações do ParallelMe nos ajustes do aparelho.',
        );
      }
      if (!_ativa(usuario)) return;
      if (!ligar) await notificacoes.cancelar();
      if (!_ativa(usuario)) return;
      await _preferencias.setBool('$_chaveConta.$usuario.avisos', ligar);
      if (!_ativa(usuario)) return;
      _avisos = ligar;
      _erroAvisos = null;
      if (!ligar) {
        _relogio?.cancel();
        _proximoAviso = null;
        _notificar();
      }
      await _planejar(usuario);
    });
  }

  Future<void> pedirHorarioExato() => _comConta((usuario) async {
    await notificacoes.permitirHorarioExato();
    await _planejar(usuario);
  });

  Future<void> _planejar(String usuario, {bool renovarNativo = true}) async {
    if (!_ativa(usuario)) return;
    _relogio?.cancel();
    final agora = DateTime.now();
    final visiveis = {..._vistas.keys, ..._aEnviar.keys};
    _pendentes = [
      for (final item in _itens.values)
        if (item.primeiraPendente(agora, visiveis)
            case final OcorrenciaAgenda ocorrencia)
          ocorrencia,
    ]..sort((a, b) => a.quando.compareTo(b.quando));
    _futuras = [
      for (final item in _itens.values)
        if (item.seguinte(agora) case final OcorrenciaAgenda ocorrencia)
          ocorrencia,
    ]..sort((a, b) => a.quando.compareTo(b.quando));

    final opcoes = [
      if (_futuras.isNotEmpty) _futuras.first.quando,
      for (final pendente in _pendentes)
        proximoReavisoAgenda(pendente.quando, agora),
    ]..sort();
    final proximo = opcoes.firstOrNull;
    _proximoAviso = _avisos ? proximo : null;
    _notificar();
    // Mesmo com avisos desligados, o item muda de Próximos para Pendentes na hora.
    if (proximo != null && (_avisos || _futuras.isNotEmpty)) {
      final destino = _avisos ? proximo : _futuras.first.quando;
      final inicioJanela = destino.subtract(antecedenciaAgenda);
      final preparar =
          _avisos && _pendentes.isEmpty && inicioJanela.isAfter(agora);
      _relogio = Timer(
        (preparar ? inicioJanela : destino).difference(agora),
        () {
          if (!_ativa(usuario)) return;
          if (!preparar && _avisos) notificacoes.tocarNoApp();
          // Dá ao sistema móvel tempo de entregar o aviso antes de renovar a fila.
          final renovar = preparar || !notificacoes.nativo || !_avisos;
          unawaited(
            _enfileirar(() => _planejar(usuario, renovarNativo: renovar)),
          );
          if (!renovar) {
            unawaited(
              Future<void>.delayed(const Duration(seconds: 20), () {
                if (_ativa(usuario) && _avisos) {
                  return _enfileirar(() => _planejar(usuario));
                }
              }),
            );
          }
        },
      );
    }
    if (_avisos && renovarNativo && notificacoes.nativo) {
      try {
        final ok = await notificacoes.atualizar(
          filaAgenda(_futuras, _pendentes, agora),
          manterRecente: (instante) => _pendentes.any((ocorrencia) {
            final atraso = instante.difference(ocorrencia.quando);
            return !atraso.isNegative &&
                atraso.inSeconds % intervaloAgenda.inSeconds == 0;
          }),
        );
        if (_ativa(usuario)) {
          _erroAvisos = ok
              ? null
              : 'Permita as notificações nos ajustes do aparelho.';
        }
      } catch (_) {
        if (_ativa(usuario)) {
          _erroAvisos = 'Não foi possível programar os avisos neste aparelho.';
        }
      }
      _notificar();
    }
  }

  void _armarSincronizacaoDiaria() {
    _dia?.cancel();
    final agora = DateTime.now();
    final proximoDia = DateTime(agora.year, agora.month, agora.day + 1);
    _dia = Timer(proximoDia.difference(agora), () => unawaited(sincronizar()));
  }

  @override
  void didChangeAppLifecycleState(AppLifecycleState state) {
    if (state == AppLifecycleState.resumed) unawaited(sincronizar());
  }

  void _notificar() {
    if (!_descartada) notifyListeners();
  }

  @override
  void dispose() {
    _descartada = true;
    _relogio?.cancel();
    _dia?.cancel();
    _api.removeListener(_sessaoMudou);
    WidgetsBinding.instance.removeObserver(this);
    super.dispose();
  }
}
