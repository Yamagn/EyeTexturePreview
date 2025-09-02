# Geminiとの連携ルール

## 文字列内の改行について

コード生成時、文字列内で改行が必要な場合は、ソースコード上で直接改行するのではなく、`\n` という文字列表現を埋め込むこと。

### 良い例
```csharp
// Good
EditorUtility.DisplayDialog("Title", "Line 1\nLine 2", "OK");
```

### 悪い例
```csharp
// Bad: コンパイルエラーの原因となる
EditorUtility.DisplayDialog("Title", "Line 1
Line 2", "OK");
```

## 返答言語について

返答は常に日本語で行うこと。