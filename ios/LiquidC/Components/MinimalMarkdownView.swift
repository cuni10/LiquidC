import SwiftUI

enum MarkdownBlock: Identifiable, Sendable {
    case heading(id: Int, level: Int, text: String)
    case taskItem(id: Int, lineIndex: Int, indentLevel: Int, isChecked: Bool, text: String)
    case bulletItem(id: Int, indentLevel: Int, text: String)
    case orderedItem(id: Int, indentLevel: Int, number: String, text: String)
    case quote(id: Int, lines: [String])
    case codeBlock(id: Int, code: String)
    case divider(id: Int)
    case paragraph(id: Int, text: String)

    var id: Int {
        switch self {
        case .heading(let id, _, _),
             .taskItem(let id, _, _, _, _),
             .bulletItem(let id, _, _),
             .orderedItem(let id, _, _, _),
             .quote(let id, _),
             .codeBlock(let id, _),
             .divider(let id),
             .paragraph(let id, _):
            return id
        }
    }
}

/// Renderizador minimalista de Markdown (CommonMark + checkboxes interactivos) para iOS 26.
struct MinimalMarkdownView: View {
    let markdown: String
    var onToggleCheckbox: ((Int) -> Void)? = nil

    static func normalizeLineEndings(_ raw: String) -> String {
        raw
            .replacingOccurrences(of: "\r\n", with: "\n")
            .replacingOccurrences(of: "\r", with: "\n")
    }

    static func toggleCheckbox(in rawMarkdown: String, atLine lineIndex: Int) -> String {
        let normalized = normalizeLineEndings(rawMarkdown)
        var lines = normalized.split(separator: "\n", omittingEmptySubsequences: false).map(String.init)
        guard lineIndex >= 0, lineIndex < lines.count else { return normalized }

        let line = lines[lineIndex]
        guard let parsed = matchTaskLine(line) else { return normalized }

        let nextMark = parsed.isChecked ? " " : "x"
        lines[lineIndex] = "\(parsed.prefix)[\(nextMark)]\(parsed.suffix)"
        return lines.joined(separator: "\n")
    }

    static func parse(_ rawMarkdown: String) -> [MarkdownBlock] {
        let normalized = normalizeLineEndings(rawMarkdown)
        let lines = normalized.split(separator: "\n", omittingEmptySubsequences: false).map(String.init)

        var blocks: [MarkdownBlock] = []
        var nextId = 0
        var paragraphBuffer: [String] = []
        var quoteBuffer: [String] = []
        var inCodeBlock = false
        var codeBuffer: [String] = []

        func flushParagraph() {
            guard !paragraphBuffer.isEmpty else { return }
            let joined = paragraphBuffer.joined(separator: " ")
            blocks.append(.paragraph(id: nextId, text: joined))
            nextId += 1
            paragraphBuffer.removeAll(keepingCapacity: true)
        }

        func flushQuote() {
            guard !quoteBuffer.isEmpty else { return }
            blocks.append(.quote(id: nextId, lines: quoteBuffer))
            nextId += 1
            quoteBuffer.removeAll(keepingCapacity: true)
        }

        for (lineIndex, rawLine) in lines.enumerated() {
            let trimmed = rawLine.trimmingCharacters(in: .whitespaces)

            if trimmed.hasPrefix("```") {
                flushParagraph()
                flushQuote()
                if inCodeBlock {
                    blocks.append(.codeBlock(id: nextId, code: codeBuffer.joined(separator: "\n")))
                    nextId += 1
                    codeBuffer.removeAll(keepingCapacity: true)
                    inCodeBlock = false
                } else {
                    inCodeBlock = true
                }
                continue
            }

            if inCodeBlock {
                codeBuffer.append(rawLine)
                continue
            }

            if trimmed.isEmpty {
                flushParagraph()
                flushQuote()
                continue
            }

            if isHorizontalRule(trimmed) {
                flushParagraph()
                flushQuote()
                blocks.append(.divider(id: nextId))
                nextId += 1
                continue
            }

            if let heading = parseHeading(trimmed) {
                flushParagraph()
                flushQuote()
                blocks.append(.heading(id: nextId, level: heading.level, text: heading.text))
                nextId += 1
                continue
            }

            if let quoteText = parseQuoteLine(rawLine) {
                flushParagraph()
                quoteBuffer.append(quoteText)
                continue
            } else {
                flushQuote()
            }

            if let task = matchTaskLine(rawLine) {
                flushParagraph()
                let indent = task.leadingSpaces / 2
                let cleanText = task.suffix.trimmingCharacters(in: .whitespaces)
                blocks.append(.taskItem(
                    id: nextId,
                    lineIndex: lineIndex,
                    indentLevel: indent,
                    isChecked: task.isChecked,
                    text: cleanText
                ))
                nextId += 1
                continue
            }

            if let bullet = matchBulletLine(rawLine) {
                flushParagraph()
                blocks.append(.bulletItem(
                    id: nextId,
                    indentLevel: bullet.leadingSpaces / 2,
                    text: bullet.text
                ))
                nextId += 1
                continue
            }

            if let ordered = matchOrderedLine(rawLine) {
                flushParagraph()
                blocks.append(.orderedItem(
                    id: nextId,
                    indentLevel: ordered.leadingSpaces / 2,
                    number: ordered.number,
                    text: ordered.text
                ))
                nextId += 1
                continue
            }

            paragraphBuffer.append(trimmed)
        }

        if inCodeBlock, !codeBuffer.isEmpty {
            blocks.append(.codeBlock(id: nextId, code: codeBuffer.joined(separator: "\n")))
        }
        flushParagraph()
        flushQuote()

        return blocks
    }

    var body: some View {
        let trimmed = Self.normalizeLineEndings(markdown).trimmingCharacters(in: .whitespacesAndNewlines)
        if trimmed.isEmpty || trimmed == "—" {
            Text("Sin notas en Markdown para esta actividad.")
                .font(.system(size: 14))
                .foregroundStyle(Color.onSurfaceVariant)
        } else {
            let blocks = Self.parse(markdown)
            VStack(alignment: .leading, spacing: 10) {
                ForEach(blocks) { block in
                    blockView(for: block)
                }
            }
            .frame(maxWidth: .infinity, alignment: .leading)
        }
    }

    @ViewBuilder
    private func blockView(for block: MarkdownBlock) -> some View {
        switch block {
        case .heading(_, let level, let text):
            let fontSize: CGFloat = level == 1 ? 19 : (level == 2 ? 16.5 : 15)
            let color: Color = level == 2 ? .neonLime : .onSurface
            Text(inlineMarkdown(text))
                .font(.system(size: fontSize, weight: .bold, design: .rounded))
                .foregroundStyle(color)
                .tint(Color.neonLime)
                .textSelection(.enabled)
                .padding(.top, level <= 2 ? 4 : 2)

        case .taskItem(_, let lineIndex, let indentLevel, let isChecked, let text):
            HStack(alignment: .top, spacing: 10) {
                Button {
                    UIImpactFeedbackGenerator(style: .light).impactOccurred()
                    onToggleCheckbox?(lineIndex)
                } label: {
                    ZStack {
                        RoundedRectangle(cornerRadius: 6, style: .continuous)
                            .fill(isChecked ? Color.neonLime : Color.white.opacity(0.08))
                            .frame(width: 22, height: 22)
                            .overlay(
                                RoundedRectangle(cornerRadius: 6, style: .continuous)
                                    .strokeBorder(
                                        isChecked ? Color.neonLime : Color.white.opacity(0.32),
                                        lineWidth: 1.2
                                    )
                            )

                        if isChecked {
                            Image(systemName: "checkmark")
                                .font(.system(size: 11.5, weight: .bold))
                                .foregroundStyle(Color.liquidBlack)
                        }
                    }
                    .padding(.top, 1)
                }
                .buttonStyle(.plain)
                .disabled(onToggleCheckbox == nil)

                Text(inlineMarkdown(text))
                    .font(.system(size: 14.5))
                    .lineSpacing(3.5)
                    .strikethrough(isChecked, color: .onSurfaceVariant)
                    .foregroundStyle(isChecked ? Color.onSurfaceVariant : Color.onSurface.opacity(0.92))
                    .tint(Color.neonLime)
                    .textSelection(.enabled)
                    .frame(maxWidth: .infinity, alignment: .leading)
            }
            .padding(.leading, CGFloat(indentLevel) * 16)

        case .bulletItem(_, let indentLevel, let text):
            HStack(alignment: .top, spacing: 8) {
                Text("•")
                    .font(.system(size: 15, weight: .bold))
                    .foregroundStyle(Color.neonLime)
                Text(inlineMarkdown(text))
                    .font(.system(size: 14.5))
                    .lineSpacing(3.5)
                    .foregroundStyle(Color.onSurface.opacity(0.92))
                    .tint(Color.neonLime)
                    .textSelection(.enabled)
                    .frame(maxWidth: .infinity, alignment: .leading)
            }
            .padding(.leading, CGFloat(indentLevel) * 16)

        case .orderedItem(_, let indentLevel, let number, let text):
            HStack(alignment: .top, spacing: 8) {
                Text("\(number).")
                    .font(.system(size: 14, weight: .semibold, design: .rounded))
                    .foregroundStyle(Color.neonLime)
                    .frame(minWidth: 18, alignment: .leading)
                Text(inlineMarkdown(text))
                    .font(.system(size: 14.5))
                    .lineSpacing(3.5)
                    .foregroundStyle(Color.onSurface.opacity(0.92))
                    .tint(Color.neonLime)
                    .textSelection(.enabled)
                    .frame(maxWidth: .infinity, alignment: .leading)
            }
            .padding(.leading, CGFloat(indentLevel) * 16)

        case .quote(_, let lines):
            HStack(alignment: .top, spacing: 10) {
                Capsule()
                    .fill(Color.neonLime)
                    .frame(width: 3)

                VStack(alignment: .leading, spacing: 5) {
                    ForEach(Array(lines.enumerated()), id: \.offset) { _, line in
                        Text(inlineMarkdown(line))
                            .font(.system(size: 14))
                            .italic()
                            .lineSpacing(3)
                            .foregroundStyle(Color.onSurface.opacity(0.86))
                            .tint(Color.neonLime)
                            .textSelection(.enabled)
                    }
                }
                .frame(maxWidth: .infinity, alignment: .leading)
            }
            .padding(12)
            .background(Color.white.opacity(0.06), in: RoundedRectangle(cornerRadius: 12, style: .continuous))

        case .codeBlock(_, let code):
            ScrollView(.horizontal, showsIndicators: false) {
                Text(code)
                    .font(.system(size: 12.5, design: .monospaced))
                    .foregroundStyle(Color.neonLime.opacity(0.92))
                    .textSelection(.enabled)
                    .frame(maxWidth: .infinity, alignment: .leading)
            }
            .padding(12)
            .background(Color.black.opacity(0.38), in: RoundedRectangle(cornerRadius: 12, style: .continuous))
            .overlay(
                RoundedRectangle(cornerRadius: 12, style: .continuous)
                    .strokeBorder(Color.white.opacity(0.10), lineWidth: 1)
            )

        case .divider:
            Rectangle()
                .fill(Color.white.opacity(0.14))
                .frame(height: 1)
                .padding(.vertical, 4)

        case .paragraph(_, let text):
            Text(inlineMarkdown(text))
                .font(.system(size: 14.5))
                .lineSpacing(4)
                .foregroundStyle(Color.onSurface.opacity(0.92))
                .tint(Color.neonLime)
                .textSelection(.enabled)
                .frame(maxWidth: .infinity, alignment: .leading)
        }
    }

    private func inlineMarkdown(_ text: String) -> AttributedString {
        if let attr = try? AttributedString(
            markdown: text,
            options: AttributedString.MarkdownParsingOptions(interpretedSyntax: .inlineOnlyPreservingWhitespace)
        ) {
            return attr
        }
        return AttributedString(text)
    }

    // MARK: - Line Parsers

    private struct TaskMatch {
        let leadingSpaces: Int
        let prefix: String
        let isChecked: Bool
        let suffix: String
    }

    private static func matchTaskLine(_ line: String) -> TaskMatch? {
        var idx = line.startIndex
        var spaces = 0
        while idx < line.endIndex && (line[idx] == " " || line[idx] == "\t") {
            spaces += line[idx] == "\t" ? 2 : 1
            idx = line.index(after: idx)
        }
        guard idx < line.endIndex else { return nil }
        let bullet = line[idx]
        guard bullet == "-" || bullet == "*" || bullet == "+" else { return nil }
        idx = line.index(after: idx)

        guard idx < line.endIndex && line[idx] == " " else { return nil }
        while idx < line.endIndex && line[idx] == " " {
            idx = line.index(after: idx)
        }

        let prefix = String(line[..<idx])
        let rest = line[idx...]
        guard rest.count >= 3, rest.first == "[" else { return nil }
        let secondIdx = rest.index(after: rest.startIndex)
        let thirdIdx = rest.index(after: secondIdx)
        guard rest[thirdIdx] == "]" else { return nil }

        let mark = rest[secondIdx]
        guard mark == " " || mark == "x" || mark == "X" else { return nil }
        let afterBracket = rest.index(after: thirdIdx)
        let suffix = String(rest[afterBracket...])
        return TaskMatch(leadingSpaces: spaces, prefix: prefix, isChecked: mark != " ", suffix: suffix)
    }

    private static func matchBulletLine(_ line: String) -> (leadingSpaces: Int, text: String)? {
        var idx = line.startIndex
        var spaces = 0
        while idx < line.endIndex && (line[idx] == " " || line[idx] == "\t") {
            spaces += line[idx] == "\t" ? 2 : 1
            idx = line.index(after: idx)
        }
        guard idx < line.endIndex else { return nil }
        let bullet = line[idx]
        guard bullet == "-" || bullet == "*" || bullet == "+" else { return nil }
        let afterBullet = line.index(after: idx)
        guard afterBullet < line.endIndex && line[afterBullet] == " " else { return nil }
        let content = line[afterBullet...].trimmingCharacters(in: .whitespaces)
        guard !content.isEmpty else { return nil }
        return (spaces, content)
    }

    private static func matchOrderedLine(_ line: String) -> (leadingSpaces: Int, number: String, text: String)? {
        var idx = line.startIndex
        var spaces = 0
        while idx < line.endIndex && (line[idx] == " " || line[idx] == "\t") {
            spaces += line[idx] == "\t" ? 2 : 1
            idx = line.index(after: idx)
        }
        let digitStart = idx
        while idx < line.endIndex && line[idx].isNumber {
            idx = line.index(after: idx)
        }
        guard idx > digitStart, idx < line.endIndex, line[idx] == "." else { return nil }
        let afterDot = line.index(after: idx)
        guard afterDot < line.endIndex && line[afterDot] == " " else { return nil }
        let number = String(line[digitStart..<idx])
        let content = line[afterDot...].trimmingCharacters(in: .whitespaces)
        guard !content.isEmpty else { return nil }
        return (spaces, number, content)
    }

    private static func parseHeading(_ trimmed: String) -> (level: Int, text: String)? {
        var level = 0
        var idx = trimmed.startIndex
        while idx < trimmed.endIndex && trimmed[idx] == "#" && level < 6 {
            level += 1
            idx = trimmed.index(after: idx)
        }
        guard level > 0, idx < trimmed.endIndex, trimmed[idx] == " " else { return nil }
        let text = trimmed[idx...].trimmingCharacters(in: .whitespaces)
        guard !text.isEmpty else { return nil }
        return (level, text)
    }

    private static func parseQuoteLine(_ rawLine: String) -> String? {
        let trimmed = rawLine.trimmingCharacters(in: .whitespaces)
        guard trimmed.hasPrefix(">") else { return nil }
        let after = trimmed.dropFirst()
        return after.first == " " ? String(after.dropFirst()) : String(after)
    }

    private static func isHorizontalRule(_ trimmed: String) -> Bool {
        let compact = trimmed.replacingOccurrences(of: " ", with: "")
        guard compact.count >= 3, let first = compact.first else { return false }
        guard first == "-" || first == "*" || first == "_" else { return false }
        return compact.allSatisfy { $0 == first }
    }
}
