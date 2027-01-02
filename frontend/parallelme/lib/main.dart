import 'package:flutter/foundation.dart';
import 'package:flutter/material.dart';
import 'package:flutter/services.dart';
import 'package:flutter_localizations/flutter_localizations.dart';

import 'agenda/agenda_notificacoes.dart';
import 'agenda/agenda_pessoal.dart';
import 'api/parallelme_api.dart';
import 'ui/acesso.dart';
import 'ui/cosmos.dart';
import 'ui/minha_agenda.dart';
import 'ui/multiverso.dart';
import 'ui/preferencias_visuais.dart';

void main() {
  WidgetsFlutterBinding.ensureInitialized();
  LicenseRegistry.addLicense(() async* {
    for (final fonte in ['Inter', 'Orbitron']) {
      final licenca = await rootBundle.loadString(
        'assets/fonts/${fonte.toLowerCase()}/OFL.txt',
      );
      yield LicenseEntryWithLineBreaks([fonte], licenca);
    }
  });
  runApp(const MyApp());
}

class MyApp extends StatefulWidget {
  const MyApp({super.key});

  @override
  State<MyApp> createState() => _ParallelMeAppState();
}

class _ParallelMeAppState extends State<MyApp> {
  final _api = ParallelMeApi();
  late final AgendaPessoal _agenda;
  var _navegador = GlobalKey<NavigatorState>();
  bool _sessaoAnterior = false;
  bool _abrirAposEntrada = false;
  Route<void>? _rotaAgenda;

  @override
  void initState() {
    super.initState();
    _agenda = AgendaPessoal(
      _api,
      AgendaNotificacoes(
        abrir: _abrirDaNotificacao,
        avisarNoApp: _avisarAgenda,
      ),
    );
  }

  void _abrirDaNotificacao() {
    if (!mounted) return;
    if (!_api.autenticado || _navegador.currentState == null) {
      _abrirAposEntrada = true;
      return;
    }
    _abrirAgenda();
  }

  Future<void> _abrirAgenda() async {
    final navegador = _navegador.currentState;
    if (navegador == null ||
        !_api.autenticado ||
        _rotaAgenda?.isActive == true) {
      return;
    }
    final rota = MaterialPageRoute<void>(
      builder: (_) => MinhaAgendaTela(agenda: _agenda),
    );
    _rotaAgenda = rota;
    await navegador.push(rota);
    if (_rotaAgenda == rota) _rotaAgenda = null;
  }

  void _avisarAgenda() {
    final contexto = _navegador.currentState?.overlay?.context;
    if (!mounted || !_api.autenticado || contexto == null) return;
    ScaffoldMessenger.maybeOf(contexto)
      ?..hideCurrentSnackBar()
      ..showSnackBar(
        SnackBar(
          content: const Text(
            'Você tem um compromisso pendente na Minha Agenda.',
          ),
          action: SnackBarAction(
            label: 'Abrir',
            onPressed: _abrirDaNotificacao,
          ),
        ),
      );
  }

  @override
  void dispose() {
    _agenda.dispose();
    _api.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) => ListenableBuilder(
    listenable: _api,
    builder: (context, _) {
      if (_sessaoAnterior != _api.autenticado) {
        _sessaoAnterior = _api.autenticado;
        _navegador = GlobalKey<NavigatorState>();
        if (_sessaoAnterior && _abrirAposEntrada) {
          _abrirAposEntrada = false;
          WidgetsBinding.instance.addPostFrameCallback((_) {
            if (mounted) _abrirAgenda();
          });
        }
      }
      final preferencias = _api.preferencias;
      final contraste = preferencias?['altoContraste'] == true;
      final movimento = preferencias?['movimentoReduzido'] == true;
      final escala = (preferencias?['escalaTexto'] as num? ?? 1)
          .clamp(.8, 2.0)
          .toDouble();
      return MaterialApp(
        key: ValueKey(_api.autenticado),
        navigatorKey: _navegador,
        title: 'ParallelMe',
        debugShowCheckedModeBanner: false,
        theme: temaParallelMe(
          brilho: Brightness.light,
          altoContraste: contraste,
          movimentoReduzido: movimento,
        ),
        darkTheme: temaParallelMe(
          altoContraste: contraste,
          movimentoReduzido: movimento,
        ),
        themeMode: switch (preferencias?['temaAplicativo']) {
          'AUTO' => ThemeMode.system,
          'CLARO' => ThemeMode.light,
          _ => ThemeMode.dark,
        },
        themeAnimationDuration: movimento
            ? Duration.zero
            : const Duration(milliseconds: 200),
        builder: (context, child) {
          final tela = MediaQuery.of(context);
          return PreferenciasVisuais(
            dados: preferencias,
            child: MediaQuery(
              data: tela.copyWith(
                textScaler: escala == 1
                    ? tela.textScaler
                    : EscalaCombinada(tela.textScaler, escala),
                disableAnimations: movimento || tela.disableAnimations,
                alwaysUse24HourFormat: preferencias != null
                    ? preferencias['formatoRelogio'] == 24
                    : tela.alwaysUse24HourFormat,
              ),
              child: child ?? const SizedBox.shrink(),
            ),
          );
        },
        locale: const Locale('pt', 'BR'),
        supportedLocales: const [Locale('pt', 'BR')],
        localizationsDelegates: GlobalMaterialLocalizations.delegates,
        home: _api.autenticado
            ? MultiversoTela(api: _api, abrirAgenda: _abrirAgenda)
            : AcessoTela(
                api: _api,
                sessaoExpirada: _api.sessaoExpirada,
                avisoAcesso: _api.avisoAcesso,
              ),
      );
    },
  );
}
