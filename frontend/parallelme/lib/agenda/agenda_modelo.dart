import 'dart:math';

import 'package:timezone/data/latest.dart' as base;
import 'package:timezone/timezone.dart' as tz;

import '../api/parallelme_api.dart';

const intervaloAgenda = Duration(minutes: 10);
const antecedenciaAgenda = Duration(minutes: 5);

enum RepeticaoAgenda {
  unica('UNICA', 'Uma vez'),
  diaria('DIARIA', 'Todos os dias'),
  mensal('MENSAL', 'Todo mês no mesmo dia');

  const RepeticaoAgenda(this.codigo, this.rotulo);
  final String codigo;
  final String rotulo;
}

class ItemAgenda {
  ItemAgenda(Dados dados)
    : id = dados['itemAgendaId'] as String,
      titulo = dados['titulo'] as String,
      anotacao = dados['anotacao'] as String,
      inicio = DateTime.tryParse(dados['dataInicial'] as String? ?? ''),
      horario = dados['horario'] as String?,
      fuso = dados['fuso'] as String?,
      repeticao = RepeticaoAgenda.values.byName(
        (dados['repeticao'] as String).toLowerCase(),
      ),
      serie = dados['serie'] as String,
      versao = dados['versao'] as String;

  final String id;
  final String titulo;
  final String anotacao;
  final DateTime? inicio;
  final String? horario;
  final String? fuso;
  final RepeticaoAgenda repeticao;
  final String serie;
  final String versao;

  tz.TZDateTime instante(DateTime dia) {
    final partes = horario!.split(':');
    return tz.TZDateTime(
      localAgenda(fuso!),
      dia.year,
      dia.month,
      dia.day,
      int.parse(partes[0]),
      int.parse(partes[1]),
    );
  }

  DateTime? diaApos(DateTime dia) {
    switch (repeticao) {
      case RepeticaoAgenda.unica:
        return null;
      case RepeticaoAgenda.diaria:
        return dia.add(const Duration(days: 1));
      case RepeticaoAgenda.mensal:
        var mes = DateTime.utc(dia.year, dia.month + 1, 1);
        final diaDoMes = inicio!.day;
        while (DateTime.utc(mes.year, mes.month, diaDoMes).month != mes.month) {
          mes = DateTime.utc(mes.year, mes.month + 1, 1);
        }
        return DateTime.utc(mes.year, mes.month, diaDoMes);
    }
  }

  OcorrenciaAgenda? primeiraPendente(DateTime agora, Set<String> vistas) {
    for (var dia = _primeiroDia; dia != null; dia = diaApos(dia)) {
      final ocorrencia = OcorrenciaAgenda(this, dia);
      if (ocorrencia.quando.isAfter(agora)) return null;
      if (!vistas.contains(ocorrencia.chave)) return ocorrencia;
    }
    return null;
  }

  OcorrenciaAgenda? seguinte(DateTime agora) {
    final primeiro = _primeiroDia;
    if (primeiro == null) return null;
    if (instante(primeiro).isAfter(agora)) {
      return OcorrenciaAgenda(this, primeiro);
    }
    if (repeticao == RepeticaoAgenda.unica) return null;

    final local = tz.TZDateTime.from(agora, localAgenda(fuso!));
    final hoje = diaAgenda(local);
    DateTime? candidato = hoje;
    if (repeticao == RepeticaoAgenda.mensal) {
      final nesteMes = DateTime.utc(hoje.year, hoje.month, primeiro.day);
      candidato = nesteMes.month == hoje.month ? nesteMes : diaApos(hoje);
    }
    if (candidato != null && !instante(candidato).isAfter(agora)) {
      candidato = diaApos(candidato);
    }
    return candidato == null ? null : OcorrenciaAgenda(this, candidato);
  }

  DateTime? get _primeiroDia => inicio == null ? null : diaAgenda(inicio!);
}

class OcorrenciaAgenda {
  const OcorrenciaAgenda(this.item, this.dia);

  final ItemAgenda item;
  final DateTime dia;

  String get chave => '${item.id}/${isoDiaAgenda(dia)}';
  DateTime get quando => item.instante(dia);
}

bool _fusosCarregados = false;

tz.Location localAgenda(String fuso) {
  if (!_fusosCarregados) {
    base.initializeTimeZones();
    _fusosCarregados = true;
  }
  return tz.getLocation(fuso);
}

DateTime diaAgenda(DateTime data) =>
    DateTime.utc(data.year, data.month, data.day);
String isoDiaAgenda(DateTime data) =>
    diaAgenda(data).toIso8601String().split('T').first;
String horaAgenda(DateTime data) =>
    '${data.hour.toString().padLeft(2, '0')}:${data.minute.toString().padLeft(2, '0')}';

DateTime proximoReavisoAgenda(DateTime primeiro, DateTime agora) {
  if (primeiro.isAfter(agora)) return primeiro;
  final numero =
      agora.difference(primeiro).inSeconds ~/ intervaloAgenda.inSeconds + 1;
  return primeiro.add(intervaloAgenda * numero);
}

/// Reserva um primeiro aviso para os próximos compromissos e ocupa o restante
/// da fila com os reavisos cronologicamente mais próximos.
List<DateTime> filaAgenda(
  List<OcorrenciaAgenda> futuras,
  List<OcorrenciaAgenda> pendentes,
  DateTime agora, {
  int limite = 60,
}) {
  final primeiras = futuras.map((o) => _emUtc(o.quando)).toSet().toList()
    ..sort();
  final instantes = <DateTime>{...primeiras.take(limite)};
  final primeirasRecorrentes = <DateTime>{};
  for (final proxima in futuras) {
    var dia = proxima.item.diaApos(proxima.dia);
    for (var repeticao = 0; dia != null && repeticao < 6; repeticao++) {
      primeirasRecorrentes.add(_emUtc(proxima.item.instante(dia)));
      dia = proxima.item.diaApos(dia);
    }
  }
  final reservaRecorrente = primeirasRecorrentes.difference(instantes).toList()
    ..sort();
  final vagasRecorrentes = min(limite ~/ 4, limite - instantes.length);
  instantes.addAll(reservaRecorrente.take(vagasRecorrentes));
  final reavisos = <DateTime>{};
  for (final ocorrencia in [...pendentes, ...futuras]) {
    final primeiro = ocorrencia.quando;
    var reaviso = primeiro.isAfter(agora)
        ? primeiro.add(intervaloAgenda)
        : proximoReavisoAgenda(primeiro, agora);
    for (var i = 0; i < limite; i++, reaviso = reaviso.add(intervaloAgenda)) {
      reavisos.add(_emUtc(reaviso));
    }
  }
  for (final reaviso in reavisos.toList()..sort()) {
    if (instantes.length >= limite) break;
    instantes.add(reaviso);
  }
  return instantes.toList()..sort();
}

DateTime _emUtc(DateTime data) => DateTime.fromMillisecondsSinceEpoch(
  data.millisecondsSinceEpoch,
  isUtc: true,
);
