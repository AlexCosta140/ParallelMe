part of 'acesso.dart';

class _EmailConfirmadoTela extends StatelessWidget {
  const _EmailConfirmadoTela({required this.email});

  final String email;

  @override
  Widget build(BuildContext context) => _ResultadoAcessoTela(
    titulo: 'E-mail confirmado',
    icone: Icons.mark_email_read_outlined,
    mensagem: 'Agora você pode entrar com este e-mail e a senha da sua conta.',
    email: email,
  );
}

class _SenhaRedefinidaTela extends StatelessWidget {
  const _SenhaRedefinidaTela();

  @override
  Widget build(BuildContext context) => const _ResultadoAcessoTela(
    titulo: 'Senha redefinida',
    icone: Icons.lock_reset_rounded,
    mensagem: 'Use sua nova senha ao entrar no ParallelMe.',
  );
}

class _ResultadoAcessoTela extends StatelessWidget {
  const _ResultadoAcessoTela({
    required this.titulo,
    required this.icone,
    required this.mensagem,
    this.email,
  });

  final String titulo;
  final IconData icone;
  final String mensagem;
  final String? email;

  @override
  Widget build(BuildContext context) => EntradaFrame(
    titulo: titulo,
    child: Column(
      crossAxisAlignment: CrossAxisAlignment.stretch,
      children: [
        PainelCosmos(
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              Icon(
                icone,
                size: 34,
                color: Theme.of(context).colorScheme.primary,
              ),
              const SizedBox(height: 12),
              if (email case final String endereco) ...[
                SelectableText(endereco),
                const SizedBox(height: 8),
              ],
              Text(mensagem),
            ],
          ),
        ),
        const SizedBox(height: 14),
        FilledButton(
          onPressed: () => Navigator.of(context).pop(),
          child: const Text('Voltar para entrar'),
        ),
      ],
    ),
  );
}

class RecuperacaoTela extends StatefulWidget {
  const RecuperacaoTela({super.key, required this.api, this.email = ''});

  final ParallelMeApi api;
  final String email;

  @override
  State<RecuperacaoTela> createState() => _RecuperacaoTelaState();
}

class _RecuperacaoTelaState extends State<RecuperacaoTela> {
  late final _email = TextEditingController(text: widget.email);
  final _form = GlobalKey<FormState>();
  bool _ocupada = false;
  String? _erro;

  @override
  void dispose() {
    _email.dispose();
    super.dispose();
  }

  Future<void> _redefinir({required bool solicitou}) async {
    final redefinida = await Navigator.of(context).push<bool>(
      MaterialPageRoute(
        builder: (_) =>
            _RedefinirSenhaTela(api: widget.api, solicitou: solicitou),
      ),
    );
    if (redefinida == true && mounted) Navigator.of(context).pop(true);
  }

  Future<void> _solicitar() async {
    if (_ocupada || !_form.currentState!.validate()) return;
    setState(() {
      _ocupada = true;
      _erro = null;
    });
    try {
      await widget.api.recuperarSenha(_email.text.trim());
      if (!mounted) return;
      setState(() => _ocupada = false);
      await _redefinir(solicitou: true);
    } catch (erro) {
      if (mounted) {
        setState(() {
          _ocupada = false;
          _erro = erroVisivel(erro);
        });
      }
    }
  }

  @override
  Widget build(BuildContext context) => PopScope(
    canPop: !_ocupada,
    child: EntradaFrame(
      titulo: 'Recupere sua conta',
      voltar: true,
      child: Form(
        key: _form,
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.stretch,
          children: [
            TextFormField(
              controller: _email,
              enabled: !_ocupada,
              validator: _validarEmail,
              keyboardType: TextInputType.emailAddress,
              autofillHints: const [AutofillHints.email],
              decoration: const InputDecoration(labelText: 'E-mail da conta'),
              textInputAction: TextInputAction.send,
              onFieldSubmitted: (_) => _solicitar(),
            ),
            if (_erro case final String erro) ...[
              const SizedBox(height: 12),
              Aviso(erro, erro: true),
            ],
            const SizedBox(height: 14),
            AcaoPrincipal(
              'Solicitar recuperação',
              acao: _solicitar,
              ocupado: _ocupada,
            ),
            TextButton(
              onPressed: _ocupada ? null : () => _redefinir(solicitou: false),
              child: const Text('Já tenho um código'),
            ),
          ],
        ),
      ),
    ),
  );
}

class _RedefinirSenhaTela extends StatefulWidget {
  const _RedefinirSenhaTela({required this.api, required this.solicitou});

  final ParallelMeApi api;
  final bool solicitou;

  @override
  State<_RedefinirSenhaTela> createState() => _RedefinirSenhaTelaState();
}

class _RedefinirSenhaTelaState extends State<_RedefinirSenhaTela> {
  final _form = GlobalKey<FormState>();
  final _token = TextEditingController();
  final _senha = TextEditingController();
  bool _ocupada = false;
  String? _erro;

  @override
  void dispose() {
    _token.dispose();
    _senha.dispose();
    super.dispose();
  }

  Future<void> _salvar() async {
    if (_ocupada || !_form.currentState!.validate()) return;
    setState(() {
      _ocupada = true;
      _erro = null;
    });
    try {
      await widget.api.redefinirSenha(_token.text.trim(), _senha.text);
      if (!mounted) return;
      _token.clear();
      _senha.clear();
      await Navigator.of(context).push<void>(
        MaterialPageRoute(builder: (_) => const _SenhaRedefinidaTela()),
      );
      if (mounted) Navigator.of(context).pop(true);
    } catch (erro) {
      if (mounted) {
        setState(() {
          _ocupada = false;
          _erro = erroVisivel(erro);
        });
      }
    }
  }

  @override
  Widget build(BuildContext context) => PopScope(
    canPop: !_ocupada,
    child: EntradaFrame(
      titulo: 'Redefina sua senha',
      voltar: true,
      child: Form(
        key: _form,
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.stretch,
          children: [
            if (widget.solicitou) ...[
              const Aviso(
                'Se a conta puder ser recuperada, você receberá um código por e-mail.',
              ),
              const SizedBox(height: 12),
            ],
            TextFormField(
              controller: _token,
              enabled: !_ocupada,
              maxLength: 64,
              autocorrect: false,
              enableSuggestions: false,
              validator: (text) =>
                  RegExp(r'^[A-Fa-f0-9]{64}$').hasMatch(text?.trim() ?? '')
                  ? null
                  : 'Cole o código de recuperação recebido por e-mail.',
              decoration: const InputDecoration(
                labelText: 'Código de recuperação',
                counterText: '',
              ),
            ),
            const SizedBox(height: 12),
            TextFormField(
              controller: _senha,
              enabled: !_ocupada,
              validator: obrigatorio,
              obscureText: true,
              autocorrect: false,
              enableSuggestions: false,
              autofillHints: const [AutofillHints.newPassword],
              decoration: const InputDecoration(labelText: 'Nova senha'),
              onFieldSubmitted: (_) => _salvar(),
            ),
            if (_erro case final String erro) ...[
              const SizedBox(height: 12),
              Aviso(erro, erro: true),
            ],
            const SizedBox(height: 14),
            AcaoPrincipal('Redefinir senha', acao: _salvar, ocupado: _ocupada),
          ],
        ),
      ),
    ),
  );
}
