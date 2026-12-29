// SPDX-License-Identifier: GPL-3.0-only
namespace DivineTrade.Core;

// Legacy serialized setting. The inspector always uses Category, independent
// of old stored modes. Values are retained for existing user settings.
public enum SmartSearchMode { Smart, Broad, Exact, Pseudo, Category = 4 }
