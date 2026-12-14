import 'package:flutter/foundation.dart';
import 'package:flutter/material.dart';
import 'package:flutter/services.dart';
import 'package:flutter_localizations/flutter_localizations.dart';

import 'api/parallelme_api.dart';
import 'ui/acesso.dart';
import 'ui/cosmos.dart';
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

  @override
  void dispose() {
    _api.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) => ListenableBuilder(
    listenable: _api,
    builder: (context, _) {
      final preferencias = _api.preferencias;
      final contraste = preferencias?['altoContraste'] == true;
      final movimento = preferencias?['movimentoReduzido'] == true;
      final escala = (preferencias?['escalaTexto'] as num? ?? 1)
          .clamp(.8, 2.0)
          .toDouble();
      return MaterialApp(
        key: ValueKey(_api.autenticado),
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
            ? MultiversoTela(api: _api)
            : AcessoTela(
                api: _api,
                sessaoExpirada: _api.sessaoExpirada,
                avisoAcesso: _api.avisoAcesso,
              ),
      );
    },
  );
}
