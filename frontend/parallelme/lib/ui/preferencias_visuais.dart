import 'package:flutter/material.dart';

import '../api/parallelme_api.dart';

class PreferenciasVisuais extends InheritedWidget {
  const PreferenciasVisuais({
    super.key,
    required this.dados,
    required super.child,
  });

  final Dados? dados;

  static Dados? de(BuildContext context) =>
      context.dependOnInheritedWidgetOfExactType<PreferenciasVisuais>()?.dados;

  @override
  bool updateShouldNotify(PreferenciasVisuais oldWidget) =>
      dados != oldWidget.dados;
}

String dataPreferida(BuildContext context, DateTime data) {
  final dia = data.day.toString().padLeft(2, '0');
  final mes = data.month.toString().padLeft(2, '0');
  final ano = data.year.toString().padLeft(4, '0');
  return switch (PreferenciasVisuais.de(context)?['formatoData']) {
    'MM/DD/YYYY' => '$mes/$dia/$ano',
    'YYYY-MM-DD' => '$ano-$mes-$dia',
    _ => '$dia/$mes/$ano',
  };
}

String horaPreferida(BuildContext context, TimeOfDay horario) {
  final formato = PreferenciasVisuais.de(context)?['formatoRelogio'];
  final minuto = horario.minute.toString().padLeft(2, '0');
  if (formato == 12) {
    final hora = horario.hourOfPeriod == 0 ? 12 : horario.hourOfPeriod;
    final periodo = horario.period == DayPeriod.am ? 'AM' : 'PM';
    return '$hora:$minuto $periodo';
  }
  return '${horario.hour.toString().padLeft(2, '0')}:$minuto';
}

class EscalaCombinada extends TextScaler {
  const EscalaCombinada(this.sistema, this.fator);

  final TextScaler sistema;
  final double fator;

  @override
  double scale(double fontSize) => sistema.scale(fontSize * fator);

  @override
  double get textScaleFactor => scale(16) / 16;

  @override
  bool operator ==(Object other) =>
      other is EscalaCombinada &&
      sistema == other.sistema &&
      fator == other.fator;

  @override
  int get hashCode => Object.hash(sistema, fator);
}
