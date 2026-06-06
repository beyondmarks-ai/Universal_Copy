import 'dart:io';

import 'package:cloud_firestore/cloud_firestore.dart';
import 'package:file_picker/file_picker.dart';
import 'package:firebase_core/firebase_core.dart';
import 'package:firebase_storage/firebase_storage.dart';
import 'package:flutter/material.dart';
import 'package:flutter/services.dart';
import 'package:mime/mime.dart';
import 'package:path/path.dart' as path;
import 'package:uuid/uuid.dart';

void main() {
  WidgetsFlutterBinding.ensureInitialized();
  runApp(const UniversalCopyApp());
}

class UniversalCopyApp extends StatelessWidget {
  const UniversalCopyApp({super.key});

  @override
  Widget build(BuildContext context) {
    return MaterialApp(
      title: 'Universal Copy',
      debugShowCheckedModeBanner: false,
      theme: ThemeData(
        colorScheme: ColorScheme.fromSeed(
          seedColor: const Color(0xFF3A7D74),
          brightness: Brightness.dark,
        ),
        scaffoldBackgroundColor: const Color(0xFF171717),
        useMaterial3: true,
      ),
      home: const UniversalCopyHome(),
    );
  }
}

class UniversalCopyHome extends StatefulWidget {
  const UniversalCopyHome({super.key});

  @override
  State<UniversalCopyHome> createState() => _UniversalCopyHomeState();
}

class _UniversalCopyHomeState extends State<UniversalCopyHome> {
  static const MethodChannel _incomingChannel = MethodChannel(
    'universal_copy/incoming',
  );

  final TextEditingController _textController = TextEditingController();
  final UniversalCopyService _service = UniversalCopyService();

  bool _isReady = false;
  bool _isBusy = false;
  String _status = 'Starting Firebase...';

  @override
  void initState() {
    super.initState();
    _initialize();
  }

  @override
  void dispose() {
    _textController.dispose();
    super.dispose();
  }

  Future<void> _initialize() async {
    try {
      await _service.initialize();
      _incomingChannel.setMethodCallHandler(_handleNativeCall);
      setState(() {
        _isReady = true;
        _status = 'Connected. Send something to Universal Clipboard.';
      });
      await _consumeInitialPayload();
    } catch (error) {
      setState(() {
        _isReady = false;
        _status =
            'Firebase is not configured yet. Add google-services.json, then run again.';
      });
    }
  }

  Future<void> _handleNativeCall(MethodCall call) async {
    if (call.method == 'incomingPayload') {
      await _uploadIncomingPayload(call.arguments);
    }
  }

  Future<void> _consumeInitialPayload() async {
    final payload = await _incomingChannel.invokeMethod<Object?>(
      'takeInitialPayload',
    );
    await _uploadIncomingPayload(payload);
  }

  Future<void> _uploadIncomingPayload(Object? payload) async {
    if (!_isReady || payload is! Map) {
      return;
    }

    final text = payload['text'];
    if (text is String && text.trim().isNotEmpty) {
      await _runUpload(() async {
        await _service.sendText(text.trim());
        _setStatus('Selected text sent to Universal Clipboard.');
      });
      return;
    }

    final filePaths = payload['filePaths'];
    if (filePaths is List) {
      await _runUpload(() async {
        var uploaded = 0;
        for (final filePath in filePaths.whereType<String>()) {
          await _service.sendFile(File(filePath));
          uploaded++;
        }
        _setStatus('$uploaded shared file(s) sent to Universal Clipboard.');
      });
    }
  }

  Future<void> _sendText() async {
    final text = _textController.text.trim();
    if (text.isEmpty) {
      _setStatus('Enter some text first.');
      return;
    }

    await _runUpload(() async {
      await _service.sendText(text);
      _textController.clear();
      _setStatus('Text sent to Universal Clipboard.');
    });
  }

  Future<void> _pickAndSend(FileType type) async {
    await _runUpload(() async {
      final result = await FilePicker.platform.pickFiles(type: type);
      final filePath = result?.files.single.path;

      if (filePath == null) {
        _setStatus('No file selected.');
        return;
      }

      await _service.sendFile(File(filePath));
      _setStatus('${path.basename(filePath)} sent to Universal Clipboard.');
    });
  }

  Future<void> _runUpload(Future<void> Function() action) async {
    if (!_isReady) {
      _setStatus('Firebase is not ready yet.');
      return;
    }

    setState(() => _isBusy = true);

    try {
      await action();
    } catch (error) {
      _setStatus('Upload failed: $error');
    } finally {
      if (mounted) {
        setState(() => _isBusy = false);
      }
    }
  }

  void _setStatus(String value) {
    if (!mounted) {
      return;
    }

    setState(() => _status = value);
  }

  @override
  Widget build(BuildContext context) {
    return Scaffold(
      appBar: AppBar(
        title: const Text('Universal Copy'),
        backgroundColor: const Color(0xFF202020),
        surfaceTintColor: Colors.transparent,
      ),
      body: SafeArea(
        child: Padding(
          padding: const EdgeInsets.all(16),
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.stretch,
            children: [
              TextField(
                controller: _textController,
                enabled: !_isBusy,
                minLines: 4,
                maxLines: 8,
                textInputAction: TextInputAction.newline,
                decoration: const InputDecoration(
                  labelText: 'Text',
                  hintText: 'Paste or type text to send',
                  border: OutlineInputBorder(),
                ),
              ),
              const SizedBox(height: 12),
              FilledButton.icon(
                onPressed: _isBusy ? null : _sendText,
                icon: const Icon(Icons.text_fields),
                label: const Text('Send Text'),
              ),
              const SizedBox(height: 18),
              Row(
                children: [
                  Expanded(
                    child: _ActionButton(
                      icon: Icons.image,
                      label: 'Image',
                      onPressed:
                          _isBusy ? null : () => _pickAndSend(FileType.image),
                    ),
                  ),
                  const SizedBox(width: 10),
                  Expanded(
                    child: _ActionButton(
                      icon: Icons.movie,
                      label: 'Video',
                      onPressed:
                          _isBusy ? null : () => _pickAndSend(FileType.video),
                    ),
                  ),
                  const SizedBox(width: 10),
                  Expanded(
                    child: _ActionButton(
                      icon: Icons.attach_file,
                      label: 'File',
                      onPressed:
                          _isBusy ? null : () => _pickAndSend(FileType.any),
                    ),
                  ),
                ],
              ),
              const SizedBox(height: 18),
              Container(
                padding: const EdgeInsets.all(12),
                decoration: BoxDecoration(
                  color: const Color(0xFF242424),
                  borderRadius: BorderRadius.circular(8),
                  border: Border.all(color: const Color(0xFF3A3A3A)),
                ),
                child: Row(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    if (_isBusy)
                      const SizedBox(
                        width: 18,
                        height: 18,
                        child: CircularProgressIndicator(strokeWidth: 2),
                      )
                    else
                      Icon(
                        _isReady ? Icons.cloud_done : Icons.cloud_off,
                        size: 20,
                      ),
                    const SizedBox(width: 10),
                    Expanded(child: Text(_status)),
                  ],
                ),
              ),
            ],
          ),
        ),
      ),
    );
  }
}

class _ActionButton extends StatelessWidget {
  const _ActionButton({
    required this.icon,
    required this.label,
    required this.onPressed,
  });

  final IconData icon;
  final String label;
  final VoidCallback? onPressed;

  @override
  Widget build(BuildContext context) {
    return OutlinedButton(
      onPressed: onPressed,
      style: OutlinedButton.styleFrom(
        padding: const EdgeInsets.symmetric(vertical: 16),
        shape: RoundedRectangleBorder(borderRadius: BorderRadius.circular(8)),
      ),
      child: Column(
        mainAxisSize: MainAxisSize.min,
        children: [
          Icon(icon),
          const SizedBox(height: 6),
          Text(label),
        ],
      ),
    );
  }
}

class UniversalCopyService {
  static const String userId = 'demo-user';

  final Uuid _uuid = const Uuid();

  Future<void> initialize() async {
    if (Firebase.apps.isEmpty) {
      await Firebase.initializeApp();
    }
  }

  Future<void> sendText(String text) async {
    final itemId = _uuid.v4();
    final title = text.length > 80 ? '${text.substring(0, 80)}...' : text;

    await _items.doc(itemId).set({
      'type': 'text',
      'title': title,
      'text': text,
      'storagePath': null,
      'fileName': null,
      'mimeType': 'text/plain',
      'sizeBytes': text.length,
      'createdAt': FieldValue.serverTimestamp(),
      'deviceId': 'android',
      'deleted': false,
    });
  }

  Future<void> sendFile(File file) async {
    final itemId = _uuid.v4();
    final fileName = path.basename(file.path);
    final mimeType = lookupMimeType(file.path) ?? 'application/octet-stream';
    final type = _typeFromMime(mimeType);
    final storagePath = 'users/$userId/items/$itemId/$fileName';

    await FirebaseStorage.instance.ref(storagePath).putFile(
          file,
          SettableMetadata(contentType: mimeType),
        );

    await _items.doc(itemId).set({
      'type': type,
      'title': fileName,
      'text': null,
      'storagePath': storagePath,
      'fileName': fileName,
      'mimeType': mimeType,
      'sizeBytes': await file.length(),
      'createdAt': FieldValue.serverTimestamp(),
      'deviceId': 'android',
      'deleted': false,
    });
  }

  CollectionReference<Map<String, dynamic>> get _items => FirebaseFirestore
      .instance
      .collection('users')
      .doc(userId)
      .collection('clipboardItems');

  static String _typeFromMime(String mimeType) {
    if (mimeType.startsWith('image/')) {
      return 'image';
    }

    if (mimeType.startsWith('video/')) {
      return 'video';
    }

    return 'file';
  }
}
