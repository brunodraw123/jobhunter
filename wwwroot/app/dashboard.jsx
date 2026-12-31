(function () {
    "use strict";
    const { useState, useEffect, useRef, useMemo } = React;

        // Componente Reutilizável de Gráficos Chart.js
        function ChartCanvas({ id, type, data, options, height = 'h-64' }) {
            const canvasRef = useRef(null);
            const chartInstanceRef = useRef(null);

            useEffect(() => {
                if (!canvasRef.current) return;
                if (typeof Chart === 'undefined') {
                    console.warn('Chart.js CDN ainda não inicializado no window.');
                    return;
                }

                if (chartInstanceRef.current) {
                    chartInstanceRef.current.destroy();
                    chartInstanceRef.current = null;
                }

                try {
                    const ctx = canvasRef.current.getContext('2d');
                    chartInstanceRef.current = new Chart(ctx, {
                        type,
                        data,
                        options: {
                            responsive: true,
                            maintainAspectRatio: false,
                            ...options
                        }
                    });
                } catch (err) {
                    console.error('Erro ao renderizar gráfico:', err);
                }

                return () => {
                    if (chartInstanceRef.current) {
                        chartInstanceRef.current.destroy();
                        chartInstanceRef.current = null;
                    }
                };
            }, [type, data, options]);

            return (
                <div className={`relative w-full ${height}`}>
                    <canvas ref={canvasRef} id={id}></canvas>
                </div>
            );
        }

        function App({ authState, onLogout }) {
            // Navegação entre abas de nível superior: 'operacional' (Hunter) ou 'analitico' (Dashboard)
            const [activeMainTab, setActiveMainTab] = useState('operacional');
            const [analyticsScope, setAnalyticsScope] = useState('real'); // Padrão: Vagas Reais para não misturar testes POC
            const [analyticsPeriod, setAnalyticsPeriod] = useState('all'); // 'all', '7d', '24h'
            const [showFifitList, setShowFifitList] = useState(true); // Exibição da listinha rápida em verdinho (Fifit Fifit)

            const [applications, setApplications] = useState([]);
            const [diagnostics, setDiagnostics] = useState([]);
            const [queries, setQueries] = useState([]);
            const [auditLogs, setAuditLogs] = useState([]);
            const [resumes, setResumes] = useState([]);
            const [logs, setLogs] = useState([]);
            const [isRunning, setIsRunning] = useState(false);
            const [videoStatus, setVideoStatus] = useState({ exists: false });
            const [showVideoModal, setShowVideoModal] = useState(false);
            const [selectedJobId, setSelectedJobId] = useState(null); // Vaga em destaque na tabela ao clicar na linha

            // Tema selecionado
            const [theme, setTheme] = useState(() => localStorage.getItem("jobhunter_theme") || "matrix65");

            // Filtro de listagem: "all", "real", "sim", "diagnostics", "queries", "audit"
            const [listFilter, setListFilter] = useState("all");

            // Parâmetros de busca
            const [platform, setPlatform] = useState("LinkedIn");
            const [scope, setScope] = useState("All");
            const [datePosted, setDatePosted] = useState("all");
            const [targetStack, setTargetStack] = useState("Auto");
            const [maxApplications, setMaxApplications] = useState(1);
            const [executionMode, setExecutionMode] = useState("CaptureOnly");
            const [pageNumber, setPageNumber] = useState(1);
            const [loading, setLoading] = useState(false);
            const [retryingJobId, setRetryingJobId] = useState(null);
            const [batchSelectedIds, setBatchSelectedIds] = useState([]);
            const [batchLoading, setBatchLoading] = useState(false);

            // Super Filtros Booleanos (Nacional / Brasil — filtro Remoto nativo f_WT=2 aplicado automaticamente na URL)
            const SUPER_PRESETS = {
                super1: '("Full Stack" OR "FullStack" OR "Full-Stack" OR "Desenvolvedor Full Stack") AND (React OR Angular) AND (".NET" OR "C#" OR "ASP.NET" OR "ASP.NET Core" OR Dotnet) NOT (Estágio OR Estagiário OR Trainee OR Aprendiz OR Intern OR Python OR Java OR PHP OR Ruby OR "React Native")',
                super2: '("Full Stack" OR "FullStack" OR "Full-Stack" OR "Desenvolvedor Full Stack") AND (".NET" OR "C#" OR "ASP.NET" OR React OR Angular) NOT (Estágio OR Estagiário OR Trainee OR Aprendiz OR Intern)',
                super3: '(".NET" OR "C#" OR "ASP.NET" OR "ASP.NET Core" OR Dotnet OR "Desenvolvedor .NET") AND (Backend OR "Back-End" OR API OR Microservices) NOT (Estágio OR Trainee OR Python OR Java OR PHP)',
                super4: '("React" OR "React.js" OR "React Developer" OR "Desenvolvedor React") AND (Frontend OR "Front-End" OR TypeScript) NOT (Estágio OR Trainee OR "React Native" OR Angular OR Vue)'
            };

            // Super Filtros Booleanos (Internacional / Global — em inglês, sem termos em PT-BR e sempre com f_WT=2 Remoto)
            const SUPER_PRESETS_INT = {
                super1: '("Full Stack" OR "FullStack" OR "Full-Stack") AND (React OR Angular) AND (".NET" OR "C#" OR "ASP.NET" OR Dotnet) NOT (Intern OR Internship OR Trainee OR Python OR Java OR PHP OR Ruby OR "React Native")',
                super2: '("Full Stack" OR "FullStack" OR "Full-Stack" OR "Software Engineer") AND (".NET" OR "C#" OR "ASP.NET" OR Dotnet) NOT (Intern OR Internship OR Trainee)',
                super3: '(".NET" OR "C#" OR "ASP.NET" OR Dotnet) AND (Backend OR "Back-End" OR API OR Microservices) NOT (Intern OR Trainee OR Python OR Java OR PHP)',
                super4: '("React" OR "React.js" OR "React Developer") AND (Frontend OR "Front-End" OR TypeScript) NOT (Intern OR Trainee OR "React Native" OR Angular OR Vue)'
            };

            const getSuperPreset = (presetKey, sc) => {
                if (sc === 'International' && SUPER_PRESETS_INT[presetKey]) return SUPER_PRESETS_INT[presetKey];
                return SUPER_PRESETS[presetKey] || '';
            };

            const [superQueryMode, setSuperQueryMode] = useState("super1");
            const [customQueryText, setCustomQueryText] = useState(SUPER_PRESETS.super1);
            const [copiedQuery, setCopiedQuery] = useState(false);
            const [showSuperFilterDetails, setShowSuperFilterDetails] = useState(true);

            // Links e Filtros Salvos de Busca (ex: Sugestões do LinkedIn)
            const [savedSearches, setSavedSearches] = useState([]);
            const [selectedSavedSearchId, setSelectedSavedSearchId] = useState('');
            const [searchSourceType, setSearchSourceType] = useState('standard'); // 'standard' ou 'saved_link'
            const [showNewSavedSearchModal, setShowNewSavedSearchModal] = useState(false);
            const [newSearchTitle, setNewSearchTitle] = useState('');
            const [newSearchUrl, setNewSearchUrl] = useState('');
            const [newSearchDescription, setNewSearchDescription] = useState('');
            const [savingSearchLoading, setSavingSearchLoading] = useState(false);
            const [copiedSavedSearchId, setCopiedSavedSearchId] = useState(null);
            const [savedSearchFilterText, setSavedSearchFilterText] = useState('');

            const handleSuperPresetChange = (presetKey) => {
                setSuperQueryMode(presetKey);
                if (presetKey !== 'none' && presetKey !== 'custom' && SUPER_PRESETS[presetKey]) {
                    setCustomQueryText(getSuperPreset(presetKey, scope));
                }
            };

            const handleCopyQuery = () => {
                if (!customQueryText) return;
                navigator.clipboard.writeText(customQueryText);
                setCopiedQuery(true);
                setTimeout(() => setCopiedQuery(false), 2000);
            };

            const terminalContainerRef = useRef(null);
            const isRunningRef = useRef(false);
            const isHiddenRef = useRef(false);

            useEffect(() => {
                const handleVisibility = () => {
                    isHiddenRef.current = document.hidden;
                };
                document.addEventListener('visibilitychange', handleVisibility);
                return () => document.removeEventListener('visibilitychange', handleVisibility);
            }, []);

            const handleThemeChange = (newTheme) => {
                setTheme(newTheme);
                localStorage.setItem("jobhunter_theme", newTheme);
            };

            const fetchApplications = async () => {
                try {
                    const res = await fetch('/api/applications');
                    if (res.ok) {
                        const data = await res.json();
                        setApplications(data);
                    }
                } catch (err) {
                    console.error("Erro ao buscar vagas:", err);
                }
            };

            const fetchDiagnostics = async () => {
                try {
                    const res = await fetch('/api/diagnostics');
                    if (res.ok) {
                        const data = await res.json();
                        setDiagnostics(data);
                    }
                } catch (err) {
                    console.error("Erro ao buscar diagnósticos:", err);
                }
            };

            const fetchQueries = async () => {
                try {
                    const res = await fetch('/api/queries');
                    if (res.ok) {
                        const data = await res.json();
                        setQueries(data);
                    }
                } catch (err) {
                    console.error("Erro ao buscar histórico de buscas:", err);
                }
            };

            const fetchAuditLogs = async () => {
                try {
                    const res = await fetch('/api/audit-logs');
                    if (res.ok) {
                        const data = await res.json();
                        setAuditLogs(data);
                    }
                } catch (err) {
                    console.error("Erro ao buscar logs de auditoria:", err);
                }
            };

            const fetchResumes = async () => {
                try {
                    const res = await fetch('/api/resumes');
                    if (res.ok) {
                        const data = await res.json();
                        setResumes(data);
                    }
                } catch (err) {
                    console.error("Erro ao buscar currículos:", err);
                }
            };

            const fetchVideoStatus = async () => {
                try {
                    const res = await fetch('/api/recordings/status');
                    if (res.ok) {
                        const data = await res.json();
                        setVideoStatus(data);
                    }
                } catch (err) {
                    console.error("Erro ao buscar gravação:", err);
                }
            };

            const fetchSavedSearches = async () => {
                try {
                    const res = await fetch('/api/saved-searches');
                    if (res.ok) {
                        const data = await res.json();
                        setSavedSearches(data);
                        if (data.length > 0 && !selectedSavedSearchId) {
                            setSelectedSavedSearchId(data[0].id);
                        }
                    }
                } catch (err) {
                    console.error("Erro ao carregar links salvos:", err);
                }
            };

            const handleCreateSavedSearch = async (e) => {
                if (e) e.preventDefault();
                if (!newSearchTitle.trim() || !newSearchUrl.trim()) {
                    alert("Por favor, informe ao menos o Título e a URL do LinkedIn.");
                    return;
                }
                setSavingSearchLoading(true);
                try {
                    const res = await fetch('/api/saved-searches', {
                        method: 'POST',
                        headers: { 'Content-Type': 'application/json' },
                        body: JSON.stringify({
                            title: newSearchTitle.trim(),
                            searchUrl: newSearchUrl.trim(),
                            description: newSearchDescription.trim() || null
                        })
                    });
                    if (res.ok) {
                        const created = await res.json();
                        await fetchSavedSearches();
                        setSelectedSavedSearchId(created.id);
                        setSearchSourceType('saved_link');
                        setShowNewSavedSearchModal(false);
                        setNewSearchTitle('');
                        setNewSearchUrl('');
                        setNewSearchDescription('');
                    } else {
                        const errData = await res.json();
                        alert(errData.message || "Erro ao salvar link de busca.");
                    }
                } catch (err) {
                    alert("Erro de comunicação ao salvar link: " + err.message);
                } finally {
                    setSavingSearchLoading(false);
                }
            };

            const handleDeleteSavedSearch = async (id, title) => {
                if (!confirm(`Deseja realmente excluir o link salvo "${title}"?`)) return;
                try {
                    const res = await fetch(`/api/saved-searches/${id}`, { method: 'DELETE' });
                    if (res.ok) {
                        await fetchSavedSearches();
                        if (selectedSavedSearchId == id) {
                            setSelectedSavedSearchId('');
                            setSearchSourceType('standard');
                        }
                    } else {
                        alert("Erro ao excluir link salvo.");
                    }
                } catch (err) {
                    alert("Erro ao excluir link: " + err.message);
                }
            };

            const handleCopySavedSearchUrl = (id, url) => {
                navigator.clipboard.writeText(url);
                setCopiedSavedSearchId(id);
                setTimeout(() => setCopiedSavedSearchId(null), 2000);
            };

            const handleRunSavedSearch = async (searchItem) => {
                if (isRunning) {
                    alert("Já existe uma automação em andamento.");
                    return;
                }
                setSelectedSavedSearchId(searchItem.id);
                setSearchSourceType('saved_link');

                setLoading(true);
                try {
                    const res = await fetch('/api/hunt/start', {
                        method: 'POST',
                        headers: { 'Content-Type': 'application/json' },
                        body: JSON.stringify({
                            platform,
                            scope,
                            datePosted,
                            targetStack,
                            maxApplications: parseInt(maxApplications),
                            mode: executionMode,
                            customQuery: null,
                            customSearchUrl: searchItem.searchUrl,
                            pageNumber: parseInt(pageNumber) || 1
                        })
                    });
                    if (res.ok) {
                        setIsRunning(true);
                    } else {
                        alert("Erro ao iniciar automação com o link salvo.");
                    }
                } catch (err) {
                    alert("Erro ao iniciar automação: " + err.message);
                } finally {
                    setLoading(false);
                }
            };

            const pollStatus = async () => {
                try {
                    const res = await fetch('/api/hunt/status');
                    if (res.ok) {
                        const data = await res.json();
                        setIsRunning(data.isRunning);
                        isRunningRef.current = !!data.isRunning;
                        setLogs(prev => {
                            const newLogs = data.logs || [];
                            if (newLogs.length !== prev.length || newLogs[newLogs.length - 1] !== prev[prev.length - 1]) {
                                return newLogs;
                            }
                            return prev;
                        });
                    }
                } catch (err) {
                    console.error("Erro no polling:", err);
                }
            };

            useEffect(() => {
                fetchApplications();
                fetchDiagnostics();
                fetchQueries();
                fetchAuditLogs();
                fetchResumes();
                fetchVideoStatus();
                fetchSavedSearches();
                pollStatus();

                let tick = 0;
                const interval = setInterval(() => {
                    // Se a aba estiver em segundo plano (minimizada ou outra aba), reduz o consumo drasticamente
                    if (isHiddenRef.current) {
                        tick++;
                        if (tick % 10 === 0) { // A cada 20s em segundo plano
                            pollStatus();
                            if (isRunningRef.current) {
                                fetchApplications();
                                fetchDiagnostics();
                            }
                        }
                        return;
                    }

                    tick++;

                    // 1. Logs do terminal: a cada 2s se rodando, a cada 4s se ocioso
                    if (isRunningRef.current || tick % 2 === 0) {
                        pollStatus();
                    }

                    // 2. Tabelas de Vagas, Diagnósticos, Auditoria e Vídeo:
                    // Se rodando: a cada 8s (4 ticks)
                    // Se ocioso: a cada 30s (15 ticks)
                    const tableInterval = isRunningRef.current ? 4 : 15;
                    if (tick % tableInterval === 0) {
                        fetchApplications();
                        fetchDiagnostics();
                        fetchAuditLogs();
                        fetchVideoStatus();
                    }

                    // 3. Consultas, Links Salvos e Currículos: atualiza a cada 60s
                    if (tick % 30 === 0) {
                        fetchQueries();
                        fetchSavedSearches();
                        fetchResumes();
                    }
                }, 2000);

                return () => clearInterval(interval);
            }, []);

            useEffect(() => {
                if (terminalContainerRef.current) {
                    terminalContainerRef.current.scrollTop = terminalContainerRef.current.scrollHeight;
                }
            }, [logs]);

            const handleStartHunt = async () => {
                setLoading(true);
                try {
                    let activeCustomUrl = null;
                    let activeLabel = null;
                    if (searchSourceType === 'saved_link' && selectedSavedSearchId) {
                        const found = savedSearches.find(s => s.id === parseInt(selectedSavedSearchId));
                        if (found) {
                            activeCustomUrl = found.searchUrl;
                            activeLabel = `🔗 Link Salvo #${found.id}: ${found.title}`;
                        }
                    } else if (searchSourceType === 'standard' && superQueryMode !== 'none') {
                        const presetNames = {
                            super1: 'Super Filtro 1 (Fullstack Estrito)',
                            super2: 'Super Filtro 2 (Fullstack Amplo)',
                            super3: 'Super Filtro 3 (.NET Backend)',
                            super4: 'Super Filtro 4 (React Frontend)',
                            custom: 'Super Query Personalizada'
                        };
                        activeLabel = `${platform} | ${scope} | ${presetNames[superQueryMode] || superQueryMode}`;
                    }

                    const res = await fetch('/api/hunt/start', {
                        method: 'POST',
                        headers: { 'Content-Type': 'application/json' },
                        body: JSON.stringify({
                            platform,
                            scope,
                            datePosted,
                            targetStack,
                            maxApplications: parseInt(maxApplications),
                            mode: executionMode,
                            customQuery: (searchSourceType === 'standard' && superQueryMode !== 'none') ? customQueryText : null,
                            customSearchUrl: activeCustomUrl,
                            pageNumber: parseInt(pageNumber) || 1,
                            label: activeLabel
                        })
                    });
                    if (res.ok) {
                        setIsRunning(true);
                    }
                } catch (err) {
                    alert("Erro no disparo: " + err.message);
                } finally {
                    setLoading(false);
                }
            };

            // =========================================================================
            // FILA DE PESQUISA GERAL / SUPER MAPEAMENTO (ADD+ & COMBOS + LINKS SALVOS)
            // =========================================================================
            const [huntQueue, setHuntQueue] = useState(() => {
                try {
                    const saved = localStorage.getItem('jobhunter_hunt_queue_v1');
                    return saved ? JSON.parse(saved) : [];
                } catch {
                    return [];
                }
            });

            useEffect(() => {
                try {
                    localStorage.setItem('jobhunter_hunt_queue_v1', JSON.stringify(huntQueue));
                } catch { }
            }, [huntQueue]);

            const SCOPE_LABELS = {
                All: '🌐 Global/Todas',
                National: '🇧🇷 Nacional',
                International: '🌍 Internacional'
            };

            const SUPER_SHORT_LABELS = {
                super1: '🔥 Super Filtro 1 (.NET + React/Ang Estrito)',
                super2: '⚡ Super Filtro 2 (Full Stack Amplo)',
                super3: '💻 Super Filtro 3 (.NET Backend Puro)',
                super4: '⚛️ Super Filtro 4 (React Front-End)',
                custom: '✏️ Query Booleana Personalizada',
                none: '📋 Filtro Padrão (Stack ' + targetStack + ')'
            };

            const handleAddCurrentToQueue = () => {
                let itemType = 'standard';
                let itemBadge = '⚡ SUPER FILTRO';
                let itemTitle = '';
                let customQueryVal = null;
                let customUrlVal = null;

                if (searchSourceType === 'saved_link') {
                    const found = savedSearches.find(s => s.id === parseInt(selectedSavedSearchId));
                    if (!found) {
                        alert('Selecione um Link Salvo válido para adicionar à fila!');
                        return;
                    }
                    itemType = 'saved_link';
                    itemBadge = '🔗 LINK DIRETO';
                    itemTitle = `#${found.id} - ${found.title}`;
                    customUrlVal = found.searchUrl;
                } else {
                    if (superQueryMode !== 'none') {
                        itemType = 'super_filter';
                        itemBadge = `⚡ ${superQueryMode.toUpperCase()}`;
                        itemTitle = SUPER_SHORT_LABELS[superQueryMode] || 'Super Filtro';
                        customQueryVal = customQueryText;
                    } else {
                        itemType = 'standard';
                        itemBadge = '📋 PADRÃO';
                        itemTitle = `Stack ${targetStack} (${platform})`;
                    }
                }

                const scopeLabel = SCOPE_LABELS[scope] || scope;
                const fullLabel = itemType === 'saved_link'
                    ? `Link Direto: ${itemTitle} (Pág. ${pageNumber})`
                    : `${platform} | ${scopeLabel} | ${itemTitle} (Pág. ${pageNumber})`;

                const newItem = {
                    uid: Date.now() + Math.random(),
                    itemType,
                    itemBadge,
                    itemTitle,
                    scopeLabel,
                    options: {
                        targetStack,
                        platform,
                        maxApplications: parseInt(maxApplications) || 3,
                        mode: executionMode,
                        scope,
                        datePosted,
                        customQuery: customQueryVal,
                        customSearchUrl: customUrlVal,
                        pageNumber: parseInt(pageNumber) || 1,
                        label: fullLabel
                    }
                };

                setHuntQueue(prev => [...prev, newItem]);
            };

            const handleAddSavedSearchToQueue = (savedItem) => {
                if (!savedItem) return;
                const fullLabel = `Link Direto: #${savedItem.id} - ${savedItem.title} (Pág. ${pageNumber})`;
                const newItem = {
                    uid: Date.now() + Math.random(),
                    itemType: 'saved_link',
                    itemBadge: '🔗 LINK DIRETO',
                    itemTitle: `#${savedItem.id} - ${savedItem.title}`,
                    scopeLabel: '🔗 URL Direta',
                    options: {
                        targetStack,
                        platform: 'LinkedIn',
                        maxApplications: parseInt(maxApplications) || 3,
                        mode: executionMode,
                        scope,
                        datePosted,
                        customQuery: null,
                        customSearchUrl: savedItem.searchUrl,
                        pageNumber: parseInt(pageNumber) || 1,
                        label: fullLabel
                    }
                };
                setHuntQueue(prev => [...prev, newItem]);
            };

            const handleLoadSuperCombo = (comboType) => {
                const newItems = [];
                const limitVal = parseInt(maxApplications) || 3;
                const pageVal = parseInt(pageNumber) || 1;
                const filterKeys = ['super1', 'super2', 'super3', 'super4'];

                const addFiltersForScope = (sc) => {
                    const scLabel = SCOPE_LABELS[sc] || sc;
                    filterKeys.forEach(key => {
                        const title = SUPER_SHORT_LABELS[key];
                        newItems.push({
                            uid: Date.now() + Math.random() + Math.random(),
                            itemType: 'super_filter',
                            itemBadge: `⚡ ${key.toUpperCase()}`,
                            itemTitle: title,
                            scopeLabel: scLabel,
                            options: {
                                targetStack: key === 'super3' ? 'Backend' : (key === 'super4' ? 'React' : 'Auto'),
                                platform: 'LinkedIn',
                                maxApplications: limitVal,
                                mode: executionMode,
                                scope: sc,
                                datePosted,
                                customQuery: getSuperPreset(key, sc),
                                customSearchUrl: null,
                                pageNumber: pageVal,
                                label: `LinkedIn | ${scLabel} | ${title} (Pág. ${pageVal})`
                            }
                        });
                    });
                };

                const addAllSavedLinks = () => {
                    savedSearches.forEach(s => {
                        newItems.push({
                            uid: Date.now() + Math.random() + Math.random(),
                            itemType: 'saved_link',
                            itemBadge: '🔗 LINK DIRETO',
                            itemTitle: `#${s.id} - ${s.title}`,
                            scopeLabel: '🔗 URL Salva no Banco',
                            options: {
                                targetStack: 'Auto',
                                platform: 'LinkedIn',
                                maxApplications: limitVal,
                                mode: executionMode,
                                scope: 'All',
                                datePosted,
                                customQuery: null,
                                customSearchUrl: s.searchUrl,
                                pageNumber: pageVal,
                                label: `Link Direto: #${s.id} - ${s.title} (Pág. ${pageVal})`
                            }
                        });
                    });
                };

                if (comboType === 'all') {
                    addFiltersForScope('National');
                    addFiltersForScope('International');
                    addAllSavedLinks();
                } else if (comboType === 'filters_both') {
                    addFiltersForScope('National');
                    addFiltersForScope('International');
                } else if (comboType === 'filters_nat') {
                    addFiltersForScope('National');
                } else if (comboType === 'filters_int') {
                    addFiltersForScope('International');
                } else if (comboType === 'saved_links') {
                    if (savedSearches.length === 0) {
                        alert('Você ainda não possui Links Salvos cadastrados no banco.');
                        return;
                    }
                    addAllSavedLinks();
                }

                setHuntQueue(prev => [...prev, ...newItems]);
            };

            const handleRemoveFromQueue = (uid) => {
                setHuntQueue(prev => prev.filter(item => item.uid !== uid));
            };

            const handleClearQueue = () => {
                setHuntQueue([]);
            };

            const handleStartBatchHunt = async () => {
                if (huntQueue.length === 0) {
                    alert('Adicione pelo menos 1 filtro ou link salvo na Fila de Pesquisa Geral (usando ADD+ ou os botões de Super Combo)!');
                    return;
                }
                setLoading(true);
                try {
                    const payload = huntQueue.map(item => item.options);
                    const res = await fetch('/api/hunt/start-batch', {
                        method: 'POST',
                        headers: { 'Content-Type': 'application/json' },
                        body: JSON.stringify(payload)
                    });
                    if (res.ok) {
                        setIsRunning(true);
                    } else {
                        const errData = await res.json().catch(() => ({}));
                        alert('Erro ao iniciar Pesquisa Geral: ' + (errData.message || res.statusText));
                    }
                } catch (err) {
                    alert('Erro ao disparar Pesquisa Geral: ' + err.message);
                } finally {
                    setLoading(false);
                }
            };

            const [verifyCode, setVerifyCode] = useState('');
            const [codeSending, setCodeSending] = useState(false);

            const handleSendCode = async () => {
                if (!verifyCode.trim()) return;
                setCodeSending(true);
                try {
                    const res = await fetch('/api/hunt/submit-code', {
                        method: 'POST',
                        headers: { 'Content-Type': 'application/json' },
                        body: JSON.stringify({ code: verifyCode.trim() })
                    });
                    if (res.ok) {
                        setVerifyCode('');
                    } else {
                        alert('Erro ao enviar código.');
                    }
                } catch (e) {
                    alert('Erro de conexão: ' + e.message);
                } finally {
                    setCodeSending(false);
                }
            };

            const handleStopHunt = async () => {
                try {
                    await fetch('/api/hunt/stop', { method: 'POST' });
                } catch (err) {
                    alert("Erro no STOP: " + err.message);
                }
            };

            const handleRetryApplication = async (id, title) => {
                if (isRunning || retryingJobId) return;
                if (!confirm(`Deseja candidatar-se / insistir na vaga #${id} "${title}"?\n\nO robô abrirá o Chromium para processar o formulário com o seletor inteligente de CV e assistência do Copilot.`)) {
                    return;
                }
                setRetryingJobId(id);
                try {
                    const res = await fetch(`/api/applications/${id}/retry`, { method: 'POST' });
                    const data = await res.json();
                    if (res.ok) {
                        setIsRunning(true);
                    } else {
                        alert(data.message || 'Erro ao iniciar reaplicação');
                    }
                } catch (err) {
                    console.error('Erro ao insistir na vaga:', err);
                    alert('Erro de comunicação com o servidor: ' + err.message);
                } finally {
                    setTimeout(() => setRetryingJobId(null), 3000);
                }
            };

            const handleBatchStatusChange = async (targetStatus) => {
                if (batchSelectedIds.length === 0) return;
                const count = batchSelectedIds.length;
                if (!confirm(`Deseja alterar o status de ${count} vaga(s) selecionada(s) para "${targetStatus}"?`)) {
                    return;
                }
                setBatchLoading(true);
                try {
                    const res = await fetch('/api/applications/batch-status', {
                        method: 'POST',
                        headers: { 'Content-Type': 'application/json' },
                        body: JSON.stringify({ ids: batchSelectedIds, status: targetStatus })
                    });
                    const data = await res.json();
                    if (res.ok) {
                        await fetchApplications();
                        setBatchSelectedIds([]);
                    } else {
                        alert(data.message || 'Erro ao atualizar status em lote.');
                    }
                } catch (err) {
                    alert('Erro ao atualizar status em lote: ' + err.message);
                } finally {
                    setBatchLoading(false);
                }
            };

            const handleBatchRetry = async () => {
                if (batchSelectedIds.length === 0) return;
                if (isRunning || batchLoading) return;
                const count = batchSelectedIds.length;

                if (!confirm(`🚀 DESEJA INICIAR O DISPARO EM SEQUÊNCIA?\n\nTotal de vagas na fila: ${count}\n\nO robô abrirá o Chromium para processar cada uma delas em sequência (uma após a outra), com o seletor inteligente de CV e motor DeepSeek.\n\nVocê poderá parar a qualquer momento clicando em [PARAR].`)) {
                    return;
                }

                setBatchLoading(true);
                try {
                    const res = await fetch('/api/applications/batch-retry', {
                        method: 'POST',
                        headers: { 'Content-Type': 'application/json' },
                        body: JSON.stringify({ ids: batchSelectedIds })
                    });
                    const data = await res.json();
                    if (res.ok) {
                        setIsRunning(true);
                        setBatchSelectedIds([]);
                    } else {
                        alert(data.message || 'Erro ao iniciar disparo em sequência.');
                    }
                } catch (err) {
                    alert('Erro de comunicação: ' + err.message);
                } finally {
                    setBatchLoading(false);
                }
            };

            const handleClearDb = async () => {
                if (!confirm("Deseja realmente limpar todos os registros da tabela?")) return;
                try {
                    const res = await fetch('/api/applications/clear', { method: 'POST' });
                    if (res.ok) {
                        fetchApplications();
                    }
                } catch (err) {
                    alert("Erro ao limpar banco: " + err.message);
                }
            };

            const handleClearAuditLogs = async () => {
                if (!confirm("Deseja realmente limpar todos os logs de auditoria de filtros?")) return;
                try {
                    const res = await fetch('/api/audit-logs/clear', { method: 'POST' });
                    if (res.ok) {
                        fetchAuditLogs();
                    }
                } catch (err) {
                    alert("Erro ao limpar logs de auditoria: " + err.message);
                }
            };

            const handleClearQueries = async () => {
                if (!confirm("Deseja realmente limpar todo o histórico de consultas de busca?")) return;
                try {
                    const res = await fetch('/api/queries/clear', { method: 'POST' });
                    if (res.ok) {
                        fetchQueries();
                    }
                } catch (err) {
                    alert("Erro ao limpar histórico de buscas: " + err.message);
                }
            };

            // ==========================================
            // ORDENAÇÃO E FILTROS DINÂMICOS (ESTILO EXCEL + BUSCA GLOBAL)
            // ==========================================
            const [sortColumn, setSortColumn] = useState('createdAt'); // 'id', 'tipo', 'createdAt', 'appliedAt', 'platform', 'status', 'titleCompany', 'detectedStack', 'resumeUsed'
            const [sortDirection, setSortDirection] = useState('desc'); // 'asc' ou 'desc'
            const [columnFilters, setColumnFilters] = useState({}); // { [colKey]: string[] | string }
            const [activeFilterMenu, setActiveFilterMenu] = useState(null); // Coluna do dropdown aberto
            const [gridSearch, setGridSearch] = useState(''); // Barra de busca no grid (ID, Descrição, Cargo, Empresa, etc.)
            const [quickStatusFilter, setQuickStatusFilter] = useState('all'); // Filtro rápido status
            const [quickStackFilter, setQuickStackFilter] = useState('all'); // Filtro rápido stack

            // Filtros dedicados para a aba de Histórico de Buscas
            const [queryDateFilter, setQueryDateFilter] = useState(''); // 'YYYY-MM-DD'
            const [querySearchText, setQuerySearchText] = useState('');
            const [queryScopeFilter, setQueryScopeFilter] = useState('all'); // 'all', 'National', 'International'

            // Fechar popover ao clicar fora sem usar backdrop transparente bloqueante
            React.useEffect(() => {
                if (!activeFilterMenu) return;
                const handleDocumentClick = (e) => {
                    if (!e.target.closest('.excel-filter-popover') && !e.target.closest('.excel-filter-btn')) {
                        setActiveFilterMenu(null);
                    }
                };
                document.addEventListener('mousedown', handleDocumentClick);
                return () => document.removeEventListener('mousedown', handleDocumentClick);
            }, [activeFilterMenu]);

            // Filtragem base por aba (Todas, Reais, POC)
            const tabFilteredApplications = applications.filter(app => {
                if (listFilter === 'real') return !app.isSimulation;
                if (listFilter === 'sim') return app.isSimulation;
                return true;
            });

            // Alternar Ordenação ao clicar no cabeçalho
            const handleSort = (colKey) => {
                if (sortColumn === colKey) {
                    setSortDirection(prev => prev === 'asc' ? 'desc' : 'asc');
                } else {
                    setSortColumn(colKey);
                    setSortDirection(colKey === 'id' ? 'desc' : 'asc');
                }
            };

            const handleQuickSort = (colKey, direction) => {
                setSortColumn(colKey);
                setSortDirection(direction);
            };

            const toggleFilterMenu = (colKey, e) => {
                if (e) {
                    e.preventDefault();
                    e.stopPropagation();
                }
                setActiveFilterMenu(prev => prev === colKey ? null : colKey);
            };

            const isFilterActive = (colKey) => {
                if (columnFilters[colKey] === undefined) return false;
                if (Array.isArray(columnFilters[colKey])) {
                    const allOpts = getDistinctColumnValues(colKey);
                    return columnFilters[colKey].length !== allOpts.length;
                }
                return typeof columnFilters[colKey] === 'string' && columnFilters[colKey].trim() !== '';
            };

            const clearColumnFilter = (colKey) => {
                setColumnFilters(prev => {
                    const next = { ...prev };
                    delete next[colKey];
                    return next;
                });
            };

            const clearAllFilters = () => {
                setGridSearch('');
                setQuickStatusFilter('all');
                setQuickStackFilter('all');
                setColumnFilters({});
                setActiveFilterMenu(null);
            };

            const isOptionChecked = (colKey, optVal) => {
                if (columnFilters[colKey] === undefined) return true;
                return columnFilters[colKey].includes(optVal);
            };

            const toggleOptionFilter = (colKey, optionVal, allOptions) => {
                setColumnFilters(prev => {
                    const allVals = allOptions.map(o => o.value);
                    const current = prev[colKey] !== undefined ? prev[colKey] : allVals;
                    let updated;
                    if (current.includes(optionVal)) {
                        updated = current.filter(v => v !== optionVal);
                    } else {
                        updated = [...current, optionVal];
                    }
                    if (updated.length === allVals.length) {
                        const next = { ...prev };
                        delete next[colKey];
                        return next;
                    }
                    return { ...prev, [colKey]: updated };
                });
            };

            const selectOnlyOption = (colKey, optionVal) => {
                setColumnFilters(prev => ({
                    ...prev,
                    [colKey]: [optionVal]
                }));
            };

            const selectAllOptions = (colKey) => {
                setColumnFilters(prev => {
                    const next = { ...prev };
                    delete next[colKey];
                    return next;
                });
            };

            const deselectAllOptions = (colKey) => {
                setColumnFilters(prev => ({
                    ...prev,
                    [colKey]: []
                }));
            };

            const setTextFilter = (colKey, text) => {
                setColumnFilters(prev => {
                    if (!text || text.trim() === '') {
                        const next = { ...prev };
                        delete next[colKey];
                        return next;
                    }
                    return { ...prev, [colKey]: text };
                });
            };

            // Extrair opções distintas da coluna com contagem
            const getDistinctColumnValues = (colKey) => {
                const map = new Map();
                tabFilteredApplications.forEach(app => {
                    let val;
                    let displayLabel;
                    if (colKey === 'tipo') {
                        val = app.isSimulation ? 'POC Teste' : 'Real ao Vivo';
                        displayLabel = val;
                    } else if (colKey === 'appliedAt') {
                        val = app.appliedAt ? 'Candidatada' : 'Pendente';
                        displayLabel = val;
                    } else if (colKey === 'resumeUsed') {
                        val = (app.resumeUsed && app.resumeUsed.includes('_EN')) ? 'EN (Internacional)' : 'PT (Nacional)';
                        displayLabel = val;
                    } else if (colKey === 'detectedStack') {
                        val = app.detectedStack || 'Outra';
                        displayLabel = val.replace('DotNet_', '.NET ');
                    } else if (colKey === 'status') {
                        val = app.status || '(Vazio)';
                        displayLabel = val;
                    } else {
                        val = app[colKey] || '(Vazio)';
                        displayLabel = val;
                    }
                    map.set(val, {
                        value: val,
                        label: displayLabel,
                        count: (map.get(val)?.count || 0) + 1
                    });
                });
                return Array.from(map.values());
            };

            // Aplicação dos Filtros e Ordenação
            const displayedApplications = React.useMemo(() => {
                let result = [...tabFilteredApplications];

                // 1. Barra de Pesquisa Rápida (ID do banco, descrição/notes, cargo, empresa, local...)
                if (gridSearch && gridSearch.trim() !== '') {
                    const rawTerm = gridSearch.trim();
                    const term = rawTerm.toLowerCase();
                    const numericTerm = rawTerm.replace(/^[#id:\s]+/i, '').trim();
                    result = result.filter(app => {
                        if (numericTerm && app.id && app.id.toString() === numericTerm) return true;
                        if (numericTerm && app.id && app.id.toString().includes(numericTerm)) return true;
                        if (app.externalJobId && app.externalJobId.toLowerCase().includes(term)) return true;
                        if (app.notes && app.notes.toLowerCase().includes(term)) return true;
                        if (app.jobTitle && app.jobTitle.toLowerCase().includes(term)) return true;
                        if (app.company && app.company.toLowerCase().includes(term)) return true;
                        if (app.location && app.location.toLowerCase().includes(term)) return true;
                        if (app.detectedStack && app.detectedStack.toLowerCase().includes(term)) return true;
                        if (app.status && app.status.toLowerCase().includes(term)) return true;
                        if (app.resumeUsed && app.resumeUsed.toLowerCase().includes(term)) return true;
                        return false;
                    });
                }

                // 2. Filtros Rápidos na Barra Superior
                if (quickStatusFilter && quickStatusFilter !== 'all') {
                    result = result.filter(app => (app.status || '') === quickStatusFilter);
                }

                if (quickStackFilter && quickStackFilter !== 'all') {
                    result = result.filter(app => (app.detectedStack || '') === quickStackFilter);
                }

                // 3. Filtros por Coluna (Estilo Excel)
                if (columnFilters.tipo !== undefined) {
                    result = result.filter(app => {
                        const v = app.isSimulation ? 'POC Teste' : 'Real ao Vivo';
                        return columnFilters.tipo.includes(v);
                    });
                }

                if (columnFilters.createdAt) {
                    const now = Date.now();
                    if (columnFilters.createdAt === 'today') {
                        const todayStart = new Date().setHours(0, 0, 0, 0);
                        result = result.filter(app => app.createdAt && new Date(app.createdAt).getTime() >= todayStart);
                    } else if (columnFilters.createdAt === '24h') {
                        result = result.filter(app => app.createdAt && (now - new Date(app.createdAt).getTime()) <= 24 * 3600 * 1000);
                    } else if (columnFilters.createdAt === '7d') {
                        result = result.filter(app => app.createdAt && (now - new Date(app.createdAt).getTime()) <= 7 * 24 * 3600 * 1000);
                    }
                }

                if (columnFilters.appliedAt !== undefined) {
                    result = result.filter(app => {
                        const v = app.appliedAt ? 'Candidatada' : 'Pendente';
                        return columnFilters.appliedAt.includes(v);
                    });
                }

                if (columnFilters.platform !== undefined) {
                    result = result.filter(app => columnFilters.platform.includes(app.platform));
                }

                if (columnFilters.status !== undefined) {
                    result = result.filter(app => columnFilters.status.includes(app.status || '(Vazio)'));
                }

                if (columnFilters.titleCompany && columnFilters.titleCompany.trim() !== '') {
                    const q = columnFilters.titleCompany.toLowerCase().trim();
                    result = result.filter(app =>
                        (app.jobTitle && app.jobTitle.toLowerCase().includes(q)) ||
                        (app.company && app.company.toLowerCase().includes(q)) ||
                        (app.location && app.location.toLowerCase().includes(q))
                    );
                }

                if (columnFilters.detectedStack !== undefined) {
                    result = result.filter(app => columnFilters.detectedStack.includes(app.detectedStack || 'Outra'));
                }

                if (columnFilters.resumeUsed !== undefined) {
                    result = result.filter(app => {
                        const v = (app.resumeUsed && app.resumeUsed.includes('_EN')) ? 'EN (Internacional)' : 'PT (Nacional)';
                        return columnFilters.resumeUsed.includes(v);
                    });
                }

                // 4. Ordenação
                if (sortColumn) {
                    result.sort((a, b) => {
                        let valA, valB;
                        if (sortColumn === 'id') {
                            valA = a.id || 0;
                            valB = b.id || 0;
                            return sortDirection === 'asc' ? valA - valB : valB - valA;
                        } else if (sortColumn === 'tipo') {
                            valA = a.isSimulation ? 'POC Teste' : 'Real ao Vivo';
                            valB = b.isSimulation ? 'POC Teste' : 'Real ao Vivo';
                        } else if (sortColumn === 'createdAt') {
                            valA = a.createdAt ? new Date(a.createdAt).getTime() : 0;
                            valB = b.createdAt ? new Date(b.createdAt).getTime() : 0;
                        } else if (sortColumn === 'appliedAt') {
                            valA = a.appliedAt ? new Date(a.appliedAt).getTime() : 0;
                            valB = b.appliedAt ? new Date(b.appliedAt).getTime() : 0;
                        } else if (sortColumn === 'titleCompany') {
                            valA = `${a.jobTitle || ''} ${a.company || ''}`.toLowerCase();
                            valB = `${b.jobTitle || ''} ${b.company || ''}`.toLowerCase();
                        } else {
                            valA = (a[sortColumn] || '').toString().toLowerCase();
                            valB = (b[sortColumn] || '').toString().toLowerCase();
                        }

                        if (valA < valB) return sortDirection === 'asc' ? -1 : 1;
                        if (valA > valB) return sortDirection === 'asc' ? 1 : -1;
                        return 0;
                    });
                }

                return result;
            }, [tabFilteredApplications, gridSearch, quickStatusFilter, quickStackFilter, columnFilters, sortColumn, sortDirection]);

            const filteredApplications = displayedApplications;
            const hasActiveFilters = Object.keys(columnFilters).length > 0 || (gridSearch && gridSearch.trim() !== '') || quickStatusFilter !== 'all' || quickStackFilter !== 'all';

            // Filtragem e busca reativa do Histórico de Buscas
            const filteredQueries = React.useMemo(() => {
                return queries.filter(q => {
                    // 1. Filtro por Data (YYYY-MM-DD)
                    if (queryDateFilter) {
                        if (!q.createdAt) return false;
                        const qDate = new Date(q.createdAt);
                        const qYear = qDate.getFullYear();
                        const qMonth = String(qDate.getMonth() + 1).padStart(2, '0');
                        const qDay = String(qDate.getDate()).padStart(2, '0');
                        const localDateStr = `${qYear}-${qMonth}-${qDay}`;
                        const isoDateStr = (typeof q.createdAt === 'string') ? q.createdAt.split('T')[0] : '';
                        if (localDateStr !== queryDateFilter && isoDateStr !== queryDateFilter) {
                            return false;
                        }
                    }

                    // 2. Filtro por Escopo
                    if (queryScopeFilter !== 'all' && q.scope !== queryScopeFilter) {
                        return false;
                    }

                    // 3. Filtro Textual (Parâmetros, URL, Stack, Escopo, Plataforma)
                    if (querySearchText && querySearchText.trim() !== '') {
                        const term = querySearchText.toLowerCase().trim();
                        const matches = 
                            (q.queryParams && q.queryParams.toLowerCase().includes(term)) ||
                            (q.searchUrl && q.searchUrl.toLowerCase().includes(term)) ||
                            (q.targetStack && q.targetStack.toLowerCase().includes(term)) ||
                            (q.scope && q.scope.toLowerCase().includes(term)) ||
                            (q.platform && q.platform.toLowerCase().includes(term)) ||
                            (q.datePosted && q.datePosted.toLowerCase().includes(term));
                        if (!matches) return false;
                    }

                    return true;
                });
            }, [queries, queryDateFilter, queryScopeFilter, querySearchText]);

            // Renderizador do Menu Dropdown Estilo Excel
            const renderFilterPopover = (colKey, label, isRight = false) => {
                const distinctOpts = getDistinctColumnValues(colKey);
                const allVals = distinctOpts.map(o => o.value);
                const isFiltered = isFilterActive(colKey);
                const selectedCount = columnFilters[colKey] !== undefined ? columnFilters[colKey].length : distinctOpts.length;

                return (
                    <div
                        onClick={(e) => e.stopPropagation()}
                        className={`excel-filter-popover absolute top-full mt-1.5 ${isRight ? 'right-0' : 'left-0'} z-[100] w-72 rounded-xl p-3 shadow-2xl border text-xs font-sans tracking-normal normal-case ${theme === 'original'
                            ? 'bg-slate-900 border-slate-700 text-slate-200 shadow-slate-950/95'
                            : theme === 'matrix100'
                                ? 'bg-[#020a04] border-green-600 text-green-300 font-mono shadow-green-950/95'
                                : 'bg-[#0b1610] border-emerald-700/90 text-slate-100 shadow-2xl'
                            }`}
                    >
                        {/* Popover Header */}
                        <div className="flex items-center justify-between pb-2 mb-2 border-b border-slate-700/50">
                            <span className="font-bold flex items-center gap-1.5 text-[11px] text-emerald-400">
                                <i className="fas fa-filter text-[9px]"></i>
                                Filtro: {label}
                            </span>
                            <button
                                type="button"
                                onClick={() => setActiveFilterMenu(null)}
                                className="text-slate-400 hover:text-white p-0.5 rounded hover:bg-slate-800 cursor-pointer"
                                title="Fechar menu"
                            >
                                <i className="fas fa-times text-[10px]"></i>
                            </button>
                        </div>

                        {/* Classificação Rápida (Sort) */}
                        <div className="flex flex-col gap-1 mb-2.5 pb-2 border-b border-slate-700/40">
                            <button
                                type="button"
                                onClick={() => handleQuickSort(colKey, 'asc')}
                                className={`w-full text-left px-2.5 py-1.5 rounded-lg flex items-center justify-between transition-colors cursor-pointer ${sortColumn === colKey && sortDirection === 'asc'
                                    ? 'bg-emerald-950 text-emerald-300 font-bold border border-emerald-600'
                                    : 'hover:bg-slate-800/60 text-slate-300'
                                    }`}
                            >
                                <span className="flex items-center gap-1.5">
                                    <i className="fas fa-sort-amount-down-alt text-emerald-400 text-[10px]"></i>
                                    {colKey === 'createdAt' || colKey === 'appliedAt' ? 'Mais antigos primeiro' : 'Classificar de A a Z'}
                                </span>
                                {sortColumn === colKey && sortDirection === 'asc' && (
                                    <span className="text-[10px] text-emerald-400 font-bold font-mono">Ativo ✓</span>
                                )}
                            </button>
                            <button
                                type="button"
                                onClick={() => handleQuickSort(colKey, 'desc')}
                                className={`w-full text-left px-2.5 py-1.5 rounded-lg flex items-center justify-between transition-colors cursor-pointer ${sortColumn === colKey && sortDirection === 'desc'
                                    ? 'bg-emerald-950 text-emerald-300 font-bold border border-emerald-600'
                                    : 'hover:bg-slate-800/60 text-slate-300'
                                    }`}
                            >
                                <span className="flex items-center gap-1.5">
                                    <i className="fas fa-sort-amount-up text-emerald-400 text-[10px]"></i>
                                    {colKey === 'createdAt' || colKey === 'appliedAt' ? 'Mais recentes primeiro' : 'Classificar de Z a A'}
                                </span>
                                {sortColumn === colKey && sortDirection === 'desc' && (
                                    <span className="text-[10px] text-emerald-400 font-bold font-mono">Ativo ✓</span>
                                )}
                            </button>
                        </div>

                        {/* Filtro de Conteúdo */}
                        {colKey === 'titleCompany' ? (
                            <div className="mb-2">
                                <label className="block text-[10px] text-slate-400 mb-1 font-semibold">Pesquisar por texto:</label>
                                <div className="relative">
                                    <input
                                        type="text"
                                        autoFocus
                                        placeholder="Digite vaga, empresa ou local..."
                                        value={columnFilters.titleCompany || ''}
                                        onChange={(e) => setTextFilter('titleCompany', e.target.value)}
                                        className="w-full bg-black/60 border border-emerald-800/70 rounded-lg px-2.5 py-1.5 text-xs text-slate-100 focus:outline-none focus:border-emerald-500 pr-6"
                                    />
                                    {columnFilters.titleCompany && (
                                        <button
                                            type="button"
                                            onClick={() => clearColumnFilter('titleCompany')}
                                            className="absolute right-2 top-1.5 text-slate-400 hover:text-white text-[10px]"
                                            title="Limpar pesquisa"
                                        >
                                            <i className="fas fa-times"></i>
                                        </button>
                                    )}
                                </div>
                            </div>
                        ) : colKey === 'createdAt' ? (
                            <div className="mb-2 space-y-1">
                                <label className="block text-[10px] text-slate-400 mb-1 font-semibold">Filtrar período:</label>
                                {[
                                    { id: 'all', label: 'Todos os períodos' },
                                    { id: 'today', label: 'Apenas Hoje' },
                                    { id: '24h', label: 'Últimas 24 horas' },
                                    { id: '7d', label: 'Últimos 7 dias' }
                                ].map(period => (
                                    <label key={period.id} className="flex items-center gap-2 px-2 py-1.5 rounded-lg hover:bg-slate-800/50 cursor-pointer text-xs">
                                        <input
                                            type="radio"
                                            name="periodFilter"
                                            checked={(columnFilters.createdAt || 'all') === period.id}
                                            onChange={() => {
                                                if (period.id === 'all') clearColumnFilter('createdAt');
                                                else setTextFilter('createdAt', period.id);
                                            }}
                                            className="text-emerald-500 focus:ring-0 cursor-pointer"
                                        />
                                        <span>{period.label}</span>
                                    </label>
                                ))}
                            </div>
                        ) : (
                            <div className="mb-2">
                                {/* Botões rápidos: Marcar Todos / Desmarcar Todos */}
                                <div className="flex items-center justify-between mb-2 pb-1.5 border-b border-slate-800">
                                    <div className="flex items-center gap-2">
                                        <button
                                            type="button"
                                            onClick={() => selectAllOptions(colKey)}
                                            className="px-2 py-0.5 rounded bg-slate-800 hover:bg-slate-700 text-slate-200 text-[10px] font-semibold transition-colors cursor-pointer"
                                            title="Marcar todos os itens"
                                        >
                                            ✓ Todos
                                        </button>
                                        <button
                                            type="button"
                                            onClick={() => deselectAllOptions(colKey)}
                                            className="px-2 py-0.5 rounded bg-slate-800 hover:bg-slate-700 text-slate-200 text-[10px] font-semibold transition-colors cursor-pointer"
                                            title="Desmarcar todos para escolher apenas um"
                                        >
                                            ✕ Nenhum
                                        </button>
                                    </div>
                                    <span className="text-[10px] text-slate-400 font-mono">
                                        {selectedCount} de {distinctOpts.length}
                                    </span>
                                </div>

                                <div className="max-h-40 overflow-y-auto custom-scroll space-y-1 pr-1">
                                    {distinctOpts.map(opt => {
                                        const isChecked = isOptionChecked(colKey, opt.value);
                                        return (
                                            <div
                                                key={opt.value}
                                                className="group flex items-center justify-between px-2 py-1 rounded-lg hover:bg-slate-800/60 transition-colors"
                                            >
                                                <label className="flex items-center gap-2 cursor-pointer flex-1 truncate pr-1">
                                                    <input
                                                        type="checkbox"
                                                        checked={isChecked}
                                                        onChange={() => toggleOptionFilter(colKey, opt.value, distinctOpts)}
                                                        className="rounded border-slate-700 text-emerald-500 focus:ring-0 cursor-pointer w-3.5 h-3.5"
                                                    />
                                                    <span className={`truncate text-xs ${isChecked ? 'text-slate-100 font-medium' : 'text-slate-500 line-through'}`}>
                                                        {opt.label}
                                                    </span>
                                                </label>
                                                <div className="flex items-center gap-1.5 shrink-0">
                                                    <button
                                                        type="button"
                                                        onClick={() => selectOnlyOption(colKey, opt.value)}
                                                        className="opacity-0 group-hover:opacity-100 px-1.5 py-0.5 rounded bg-emerald-950 text-emerald-400 hover:bg-emerald-900 border border-emerald-700 text-[9px] font-bold transition-all cursor-pointer"
                                                        title={`Filtrar apenas '${opt.label}'`}
                                                    >
                                                        Apenas
                                                    </button>
                                                    <span className="text-[10px] font-mono px-1.5 py-0.5 rounded bg-black/50 text-emerald-400 border border-slate-800 font-bold min-w-[20px] text-center">
                                                        {opt.count}
                                                    </span>
                                                </div>
                                            </div>
                                        );
                                    })}
                                </div>
                            </div>
                        )}

                        {/* Popover Footer */}
                        <div className="flex items-center justify-between pt-2 border-t border-slate-700/40 text-[10px]">
                            {isFiltered ? (
                                <button
                                    type="button"
                                    onClick={() => clearColumnFilter(colKey)}
                                    className="text-amber-400 hover:text-amber-300 underline font-bold cursor-pointer flex items-center gap-1"
                                >
                                    <i className="fas fa-undo text-[8.5px]"></i>
                                    <span>Limpar filtro</span>
                                </button>
                            ) : (
                                <span className="text-slate-500 italic">Todos visíveis</span>
                            )}
                            <button
                                type="button"
                                onClick={() => setActiveFilterMenu(null)}
                                className="px-3 py-1 rounded bg-emerald-600 hover:bg-emerald-500 text-slate-950 font-bold transition-all shadow-sm cursor-pointer"
                            >
                                OK
                            </button>
                        </div>
                    </div>
                );
            };

            // Estilos dinâmicos
            const t = {
                bodyBg: theme === 'original' ? 'bg-slate-950 text-slate-100' : theme === 'matrix100' ? 'bg-[#020603] text-green-400 font-mono' : 'bg-[#080d0a] text-slate-100 font-sans',
                cardBg: theme === 'original' ? 'bg-slate-900/70 border-slate-800' : theme === 'matrix100' ? 'bg-[#030d06]/90 border-green-800 matrix-box-100' : 'bg-[#0f1813]/80 border-emerald-950/80 matrix-box-65',
                headerBg: theme === 'original' ? 'bg-slate-900/80 border-slate-800' : theme === 'matrix100' ? 'bg-[#020904]/95 border-green-900' : 'bg-[#0a120e]/90 border-emerald-950',
                inputBg: theme === 'original' ? 'bg-slate-950 border-slate-700 text-slate-200' : theme === 'matrix100' ? 'bg-[#020603] border-green-700 text-green-300' : 'bg-[#070e0a] border-emerald-900 text-emerald-200',
                btnPrimary: theme === 'original'
                    ? 'bg-gradient-to-r from-cyan-500 to-indigo-600 hover:from-cyan-400 hover:to-indigo-500 text-white shadow-cyan-500/20'
                    : theme === 'matrix100'
                        ? 'bg-green-950 border border-green-400 text-green-300 hover:bg-green-900 matrix-glow-100'
                        : 'bg-emerald-600 hover:bg-emerald-500 text-slate-950 font-bold shadow-lg shadow-emerald-900/30',
                accentColor: theme === 'original' ? 'text-cyan-400' : theme === 'matrix100' ? 'text-green-400 matrix-glow-100' : 'text-emerald-400 font-semibold',
                subText: theme === 'original' ? 'text-slate-400' : theme === 'matrix100' ? 'text-green-600' : 'text-slate-400',
            };

            const getPlatformBadge = (plat) => {
                if (theme === 'original') {
                    return plat === 'LinkedIn'
                        ? <span className="px-2 py-0.5 text-xs font-semibold rounded bg-sky-950 text-sky-400 border border-sky-800"><i className="fab fa-linkedin mr-1"></i>LinkedIn</span>
                        : <span className="px-2 py-0.5 text-xs font-semibold rounded bg-blue-950 text-blue-300 border border-blue-800"><i className="fas fa-search mr-1"></i>Indeed</span>;
                }
                return <span className="px-2 py-0.5 text-xs font-mono font-bold rounded bg-emerald-950/80 text-emerald-400 border border-emerald-800">[{plat}]</span>;
            };

            const getOriginBadge = (isSim) => {
                if (isSim) {
                    return <span className="px-2 py-0.5 text-[10px] font-bold rounded bg-amber-950/80 text-amber-400 border border-amber-800 tracking-wider">POC TESTE</span>;
                }
                return <span className="px-2 py-0.5 text-[10px] font-bold rounded bg-emerald-950/80 text-emerald-300 border border-emerald-500 tracking-wider">REAL AO VIVO</span>;
            };

            const getStackBadge = (stack) => {
                if (theme === 'original') {
                    switch (stack) {
                        case 'DotNet_React': return <span className="px-2.5 py-1 text-xs font-semibold rounded-full bg-cyan-950 text-cyan-400 border border-cyan-800"><i className="fab fa-react mr-1.5"></i>.NET + React</span>;
                        case 'DotNet_Angular': return <span className="px-2.5 py-1 text-xs font-semibold rounded-full bg-rose-950 text-rose-400 border border-rose-800"><i className="fab fa-angular mr-1.5"></i>.NET + Angular</span>;
                        default: return <span className="px-2.5 py-1 text-xs font-semibold rounded-full bg-indigo-950 text-indigo-400 border border-indigo-800"><i className="fas fa-server mr-1.5"></i>.NET Back-End</span>;
                    }
                }
                return <span className="px-2 py-0.5 text-xs font-mono font-bold rounded bg-emerald-950 text-emerald-300 border border-emerald-700">{stack.replace('DotNet_', '.NET ')}</span>;
            };

            const getStatusBadge = (status) => {
                if (status === 'Candidatada') {
                    return <span className="px-2.5 py-1 text-xs font-semibold rounded-full bg-emerald-950 text-emerald-400 border border-emerald-700"><i className="fas fa-check-circle mr-1.5"></i>Candidatada</span>;
                }
                if (status === 'Requer Revisão') {
                    return <span className="px-2.5 py-1 text-xs font-semibold rounded-full bg-amber-950 text-amber-300 border border-amber-600 animate-pulse"><i className="fas fa-exclamation-triangle mr-1.5"></i>Requer Revisão</span>;
                }
                if (status === 'Trancada' || status === 'Encerrada') {
                    return <span className="px-2.5 py-1 text-xs font-semibold rounded-full bg-rose-950/90 text-rose-300 border border-rose-800"><i className="fas fa-lock mr-1.5"></i>Trancada</span>;
                }
                if (status.includes('Externa')) {
                    return <span className="px-2.5 py-1 text-xs font-semibold rounded-full bg-purple-950 text-purple-300 border border-purple-800"><i className="fas fa-external-link-alt mr-1.5"></i>Externa (Site)</span>;
                }
                return <span className="px-2.5 py-1 text-xs font-semibold rounded-full bg-blue-950 text-blue-400 border border-blue-800"><i className="fas fa-map-pin mr-1.5"></i>Capturada</span>;
            };

            const formatDate = (dateStr) => {
                if (!dateStr) return "-";
                try {
                    const d = new Date(dateStr);
                    if (isNaN(d.getTime())) return "-";
                    return d.toLocaleString('pt-BR', {
                        day: '2-digit',
                        month: '2-digit',
                        hour: '2-digit',
                        minute: '2-digit'
                    });
                } catch {
                    return "-";
                }
            };

            const realCount = applications.filter(a => !a.isSimulation).length;
            const simCount = applications.filter(a => a.isSimulation).length;

            // Lista rápida das vagas reais candidatadas com sucesso (Fifit Fifit) - 100% Reais Confirmadas
            const realCandidatasList = useMemo(() => {
                return applications
                    .filter(a => !a.isSimulation && a.status === 'Candidatada')
                    .sort((a, b) => (new Date(b.appliedAt || b.createdAt || 0)) - (new Date(a.appliedAt || a.createdAt || 0)));
            }, [applications]);

            // ==========================================
            // MÉTRICAS E AGREGAÇÕES PARA O PAINEL ANALÍTICO
            // ==========================================
            const analyticsData = useMemo(() => {
                let list = applications;
                if (analyticsScope === 'real') list = list.filter(a => !a.isSimulation);
                else if (analyticsScope === 'sim') list = list.filter(a => a.isSimulation);

                const now = Date.now();
                if (analyticsPeriod === '24h') {
                    list = list.filter(a => {
                        const dateVal = a.appliedAt || a.createdAt;
                        return dateVal && (now - new Date(dateVal).getTime()) <= 24 * 3600 * 1000;
                    });
                } else if (analyticsPeriod === '7d') {
                    list = list.filter(a => {
                        const dateVal = a.appliedAt || a.createdAt;
                        return dateVal && (now - new Date(dateVal).getTime()) <= 7 * 24 * 3600 * 1000;
                    });
                }

                const total = list.length;
                const realTot = list.filter(a => !a.isSimulation).length;
                const simTot = list.filter(a => a.isSimulation).length;

                const candidatas = list.filter(a => a.status === 'Candidatada').length;
                const revisao = list.filter(a => a.status === 'Requer Revisão').length;
                const trancadas = list.filter(a => a.status === 'Trancada' || a.status === 'Encerrada').length;
                const capturadas = list.filter(a => a.status === 'Capturada').length;

                const processadas = candidatas + revisao + trancadas;
                const naoProcessadas = Math.max(0, total - processadas);
                const taxaSucesso = processadas > 0 ? ((candidatas / processadas) * 100).toFixed(1) : '0.0';
                const taxaGlobal = total > 0 ? ((candidatas / total) * 100).toFixed(1) : '0.0';
                const pctCandidatasProc = processadas > 0 ? (candidatas / processadas) * 100 : 0;
                const pctRevisaoProc = processadas > 0 ? (revisao / processadas) * 100 : 0;
                const pctTrancadasProc = processadas > 0 ? (trancadas / processadas) * 100 : 0;

                // Agrupamento por dia (Tentativas e Candidaturas Efetivas por dia)
                const dailyMap = {};
                list.forEach(a => {
                    const dateVal = a.appliedAt || a.createdAt;
                    if (!dateVal) return;
                    const d = new Date(dateVal);
                    const y = d.getFullYear();
                    const m = String(d.getMonth() + 1).padStart(2, '0');
                    const day = String(d.getDate()).padStart(2, '0');
                    const sortKey = `${y}-${m}-${day}`;
                    const label = `${day}/${m}`;
                    if (!dailyMap[sortKey]) {
                        dailyMap[sortKey] = {
                            label,
                            sortKey,
                            total: 0,
                            candidatas: 0,
                            revisao: 0,
                            trancadas: 0,
                            capturadas: 0
                        };
                    }
                    dailyMap[sortKey].total++;
                    if (a.status === 'Candidatada') dailyMap[sortKey].candidatas++;
                    else if (a.status === 'Requer Revisão') dailyMap[sortKey].revisao++;
                    else if (a.status === 'Trancada' || a.status === 'Encerrada') dailyMap[sortKey].trancadas++;
                    else dailyMap[sortKey].capturadas++;
                });

                const dailyStats = Object.values(dailyMap).sort((a, b) => a.sortKey.localeCompare(b.sortKey));
                const activeDaysCount = dailyStats.length || 1;
                const mediaDiaria = (total / activeDaysCount).toFixed(1);

                // Agrupamento por Stack
                const stackCounts = {
                    'DotNet_React': { label: '.NET + React', total: 0, candidatas: 0 },
                    'DotNet_Angular': { label: '.NET + Angular', total: 0, candidatas: 0 },
                    'DotNet_Backend': { label: '.NET Backend', total: 0, candidatas: 0 },
                    'Outra': { label: 'Outras Stacks', total: 0, candidatas: 0 }
                };
                list.forEach(a => {
                    const stKey = stackCounts[a.detectedStack] ? a.detectedStack : 'Outra';
                    stackCounts[stKey].total++;
                    if (a.status === 'Candidatada') stackCounts[stKey].candidatas++;
                });

                // Agrupamento por Currículo (CVs)
                const cvMap = {};
                list.forEach(a => {
                    const cvName = a.resumeUsed || 'Não informado';
                    const isEn = cvName.includes('_EN');
                    if (!cvMap[cvName]) {
                        cvMap[cvName] = { name: cvName, isEn, total: 0, candidatas: 0 };
                    }
                    cvMap[cvName].total++;
                    if (a.status === 'Candidatada') cvMap[cvName].candidatas++;
                });
                const cvStats = Object.values(cvMap).sort((a, b) => b.total - a.total);

                // Top Empresas
                const compMap = {};
                list.forEach(a => {
                    const comp = (a.company || 'Empresa Confidencial').trim();
                    if (!compMap[comp]) {
                        compMap[comp] = {
                            name: comp,
                            total: 0,
                            candidatas: 0,
                            revisao: 0,
                            trancadas: 0,
                            lastStatus: a.status,
                            lastDate: a.createdAt,
                            location: a.location || 'Remoto'
                        };
                    }
                    compMap[comp].total++;
                    if (a.status === 'Candidatada') compMap[comp].candidatas++;
                    else if (a.status === 'Requer Revisão') compMap[comp].revisao++;
                    else if (a.status === 'Trancada' || a.status === 'Encerrada') compMap[comp].trancadas++;
                });
                const topCompanies = Object.values(compMap).sort((a, b) => b.total - a.total).slice(0, 7);

                return {
                    total,
                    realTot,
                    simTot,
                    candidatas,
                    revisao,
                    trancadas,
                    capturadas,
                    processadas,
                    naoProcessadas,
                    taxaSucesso,
                    taxaGlobal,
                    pctCandidatasProc,
                    pctRevisaoProc,
                    pctTrancadasProc,
                    dailyStats,
                    activeDaysCount,
                    mediaDiaria,
                    stackStats: Object.values(stackCounts),
                    cvStats,
                    topCompanies
                };
            }, [applications, analyticsScope, analyticsPeriod]);

            // Configurações dos Gráficos Chart.js
            const dailyChartData = useMemo(() => ({
                labels: analyticsData.dailyStats.map(d => d.label),
                datasets: [
                    {
                        label: 'Candidatada (Sucesso)',
                        data: analyticsData.dailyStats.map(d => d.candidatas),
                        backgroundColor: '#10b981',
                        borderRadius: 4
                    },
                    {
                        label: 'Requer Revisão',
                        data: analyticsData.dailyStats.map(d => d.revisao),
                        backgroundColor: '#f59e0b',
                        borderRadius: 4
                    },
                    {
                        label: 'Trancada',
                        data: analyticsData.dailyStats.map(d => d.trancadas),
                        backgroundColor: '#f43f5e',
                        borderRadius: 4
                    },
                    {
                        label: 'Capturada',
                        data: analyticsData.dailyStats.map(d => d.capturadas),
                        backgroundColor: '#0ea5e9',
                        borderRadius: 4
                    }
                ]
            }), [analyticsData.dailyStats]);

            const dailyChartOptions = useMemo(() => ({
                responsive: true,
                maintainAspectRatio: false,
                scales: {
                    x: {
                        stacked: true,
                        grid: { color: 'rgba(255, 255, 255, 0.05)' },
                        ticks: { color: '#94a3b8', font: { size: 10 } }
                    },
                    y: {
                        stacked: true,
                        beginAtZero: true,
                        grid: { color: 'rgba(255, 255, 255, 0.05)' },
                        ticks: { color: '#94a3b8', font: { size: 10 }, stepSize: 1 }
                    }
                },
                plugins: {
                    legend: {
                        position: 'top',
                        labels: { color: '#cbd5e1', boxWidth: 10, font: { size: 10.5 } }
                    },
                    tooltip: {
                        mode: 'index',
                        intersect: false
                    }
                }
            }), []);

            const statusChartData = useMemo(() => ({
                labels: ['Candidatadas', 'Requer Revisão', 'Trancadas', 'Capturadas'],
                datasets: [
                    {
                        data: [
                            analyticsData.candidatas,
                            analyticsData.revisao,
                            analyticsData.trancadas,
                            analyticsData.capturadas
                        ],
                        backgroundColor: ['#10b981', '#f59e0b', '#f43f5e', '#0ea5e9'],
                        borderColor: '#020603',
                        borderWidth: 2,
                        cutout: '70%'
                    }
                ]
            }), [analyticsData.candidatas, analyticsData.revisao, analyticsData.trancadas, analyticsData.capturadas]);

            const statusChartOptions = useMemo(() => ({
                responsive: true,
                maintainAspectRatio: false,
                plugins: {
                    legend: {
                        position: 'bottom',
                        labels: { color: '#cbd5e1', boxWidth: 10, font: { size: 10.5 } }
                    }
                }
            }), []);

            const stackChartData = useMemo(() => ({
                labels: analyticsData.stackStats.map(s => s.label),
                datasets: [
                    {
                        label: 'Total de Vagas',
                        data: analyticsData.stackStats.map(s => s.total),
                        backgroundColor: '#0284c7',
                        borderRadius: 4
                    },
                    {
                        label: 'Candidaturas Confirmadas',
                        data: analyticsData.stackStats.map(s => s.candidatas),
                        backgroundColor: '#10b981',
                        borderRadius: 4
                    }
                ]
            }), [analyticsData.stackStats]);

            const stackChartOptions = useMemo(() => ({
                indexAxis: 'y',
                responsive: true,
                maintainAspectRatio: false,
                scales: {
                    x: {
                        beginAtZero: true,
                        grid: { color: 'rgba(255, 255, 255, 0.05)' },
                        ticks: { color: '#94a3b8', font: { size: 10 }, stepSize: 1 }
                    },
                    y: {
                        grid: { color: 'rgba(255, 255, 255, 0.05)' },
                        ticks: { color: '#cbd5e1', font: { size: 10.5 } }
                    }
                },
                plugins: {
                    legend: {
                        position: 'top',
                        labels: { color: '#cbd5e1', boxWidth: 10, font: { size: 10.5 } }
                    }
                }
            }), []);

            const cvChartData = useMemo(() => ({
                labels: analyticsData.cvStats.slice(0, 6).map(c => c.name.replace('Bruno_Nascimento_CV_', '').replace('.docx', '')),
                datasets: [
                    {
                        label: 'Aplicações Realizadas',
                        data: analyticsData.cvStats.slice(0, 6).map(c => c.total),
                        backgroundColor: analyticsData.cvStats.slice(0, 6).map(c => c.isEn ? '#06b6d4' : '#10b981'),
                        borderRadius: 4
                    }
                ]
            }), [analyticsData.cvStats]);

            const cvChartOptions = useMemo(() => ({
                responsive: true,
                maintainAspectRatio: false,
                scales: {
                    x: {
                        grid: { color: 'rgba(255, 255, 255, 0.05)' },
                        ticks: { color: '#cbd5e1', font: { size: 9.5 } }
                    },
                    y: {
                        beginAtZero: true,
                        grid: { color: 'rgba(255, 255, 255, 0.05)' },
                        ticks: { color: '#94a3b8', font: { size: 10 }, stepSize: 1 }
                    }
                },
                plugins: {
                    legend: { display: false }
                }
            }), []);

            return (
                <div className={`min-h-screen flex flex-col ${t.bodyBg} transition-colors duration-200`}>
                    {/* Header */}
                    <header className={`border-b ${t.headerBg} backdrop-blur-md sticky top-0 z-50 px-6 py-3.5`}>
                        <div className="max-w-[1720px] mx-auto flex flex-col md:flex-row justify-between items-center gap-4">
                            <div className="flex items-center gap-3">
                                <div className="w-10 h-10 rounded-xl bg-gradient-to-tr from-emerald-500 to-cyan-600 flex items-center justify-center text-slate-950 font-bold shadow-lg">
                                    <i className="fas fa-robot text-lg"></i>
                                </div>
                                <div>
                                    <div className="flex items-center gap-2">
                                        <h1 className={`text-lg font-bold tracking-tight ${t.accentColor}`}>
                                            JobHunter AI
                                        </h1>
                                        <span className="text-[10px] bg-slate-800/80 px-2 py-0.5 rounded font-mono border border-slate-700/60">
                                            .NET 8 + React
                                        </span>
                                    </div>
                                    <p className={`text-xs ${t.subText}`}>Automação com Playwright, STOP Imediato & SQL Server</p>
                                </div>
                            </div>

                            {/* Theme Selector */}
                            <div className="flex items-center bg-black/40 p-1 rounded-xl border border-slate-800/80 text-xs">
                                <span className="text-[11px] text-slate-400 px-2.5 font-medium hidden sm:inline">Visual:</span>
                                <button
                                    onClick={() => handleThemeChange('original')}
                                    className={`px-3 py-1 rounded-lg transition-all ${theme === 'original'
                                        ? 'bg-cyan-600 text-white font-bold shadow-sm'
                                        : 'text-slate-400 hover:text-slate-200'
                                        }`}
                                >
                                    Original
                                </button>
                                <button
                                    onClick={() => handleThemeChange('matrix65')}
                                    className={`px-3 py-1 rounded-lg transition-all ${theme === 'matrix65'
                                        ? 'bg-emerald-600 text-slate-950 font-bold shadow-sm'
                                        : 'text-slate-400 hover:text-emerald-400'
                                        }`}
                                >
                                    Matrix 65%
                                </button>
                                <button
                                    onClick={() => handleThemeChange('matrix100')}
                                    className={`px-3 py-1 rounded-lg transition-all font-mono ${theme === 'matrix100'
                                        ? 'bg-green-950 border border-green-500 text-green-300 font-bold matrix-glow-100'
                                        : 'text-slate-400 hover:text-green-400'
                                        }`}
                                >
                                    Matrix 100%
                                </button>
                            </div>

                            {/* Status Indicators, Docs Portal, DeepSeek Usage & Log Button */}
                            <div className="flex flex-wrap items-center justify-center md:justify-end gap-2 text-xs">
                                <a
                                    href="/docs/"
                                    target="_blank"
                                    rel="noopener noreferrer"
                                    className="flex items-center gap-1.5 bg-slate-900 hover:bg-slate-800 border border-emerald-600/70 hover:border-emerald-400 px-3 py-1.5 rounded-lg text-emerald-300 hover:text-emerald-200 font-semibold cursor-pointer transition-all shadow-md active:scale-95"
                                    title="Abrir Portal de Documentação Viva (Modo Usuário, Modo Desenvolvedor, Mermaid & Swagger)"
                                >
                                    <i className="fas fa-book-open text-xs text-emerald-400"></i>
                                    <span>Documentação</span>
                                    <i className="fas fa-external-link-alt text-[8px] text-emerald-400/80"></i>
                                </a>

                                <a
                                    href="https://platform.deepseek.com/usage"
                                    target="_blank"
                                    rel="noopener noreferrer"
                                    className="flex items-center gap-1.5 bg-slate-900 hover:bg-slate-800 border border-cyan-600/70 hover:border-cyan-400 px-3 py-1.5 rounded-lg text-cyan-300 hover:text-cyan-200 font-semibold cursor-pointer transition-all shadow-md active:scale-95"
                                    title="Abrir painel oficial da API DeepSeek para acompanhar consumo, tokens e requisições"
                                >
                                    <i className="fas fa-microchip text-xs text-cyan-400"></i>
                                    <span>DeepSeek Usage</span>
                                    <i className="fas fa-external-link-alt text-[8px] text-cyan-400/80"></i>
                                </a>

                                <a
                                    href="/api/logs/raw"
                                    target="_blank"
                                    rel="noopener noreferrer"
                                    className="flex items-center gap-1.5 bg-slate-900 hover:bg-slate-800 border border-amber-600/70 hover:border-amber-400 px-3 py-1.5 rounded-lg text-amber-300 hover:text-amber-200 font-semibold cursor-pointer transition-all shadow-md active:scale-95"
                                    title="Abrir arquivo de log bruto (.log) completo em nova aba (estilo log do IIS)"
                                >
                                    <i className="fas fa-file-alt text-xs text-amber-400"></i>
                                    <span>Log Completo (.log)</span>
                                    <i className="fas fa-external-link-alt text-[8px] text-amber-400/80"></i>
                                </a>

                                {videoStatus.exists && (
                                    <button
                                        onClick={() => setShowVideoModal(true)}
                                        className="flex items-center gap-1.5 bg-purple-950/80 hover:bg-purple-900 border border-purple-600/80 px-3 py-1.5 rounded-lg text-purple-300 font-semibold cursor-pointer transition-all shadow-md active:scale-95"
                                        title="Assistir gravação da última aplicação"
                                    >
                                        <i className="fas fa-video text-xs text-purple-400"></i>
                                        <span>Vídeo Disponível</span>
                                        <span className="w-1.5 h-1.5 rounded-full bg-emerald-400 animate-pulse"></span>
                                    </button>
                                )}
                                <div className="flex items-center gap-2 bg-black/30 px-3 py-1.5 rounded-lg border border-slate-800">
                                    <span className="w-2 h-2 rounded-full bg-emerald-400 animate-pulse"></span>
                                    <span className={t.subText}>SQL:</span>
                                    <span className="font-mono text-emerald-400 font-semibold">JobHunterDb</span>
                                </div>
                                <div className={`flex items-center gap-2 px-3 py-1.5 rounded-lg border font-semibold ${isRunning
                                    ? 'bg-amber-950/80 border-amber-600 text-amber-300'
                                    : 'bg-black/30 border-slate-800 text-slate-400'
                                    }`}>
                                    <span className={`w-2 h-2 rounded-full ${isRunning ? 'bg-amber-400 animate-ping' : 'bg-slate-500'}`}></span>
                                    <span>{isRunning ? 'BUSCANDO AO VIVO' : 'OCIOSO'}</span>
                                </div>
                                {authState?.authEnabled && (
                                    <button
                                        type="button"
                                        onClick={onLogout}
                                        className="flex items-center gap-1.5 bg-rose-950/70 hover:bg-rose-900/90 border border-rose-600/70 hover:border-rose-400 px-3 py-1.5 rounded-lg text-rose-200 hover:text-white font-semibold cursor-pointer transition-all shadow-md active:scale-95"
                                        title={`Sessão autenticada como ${authState.username} — clique para sair (Logout)`}
                                    >
                                        <i className="fas fa-sign-out-alt text-xs text-rose-300"></i>
                                        <span>Sair ({authState.username})</span>
                                    </button>
                                )}
                            </div>
                        </div>
                    </header>

                    {/* Main Workspace */}
                    <main className="flex-1 max-w-[1720px] w-full mx-auto p-4 space-y-3.5">
                        {/* Top Nav: Alternar entre 'Operação Hunter' e 'Painel Analítico' */}
                        <div className="flex flex-col sm:flex-row sm:items-center justify-between gap-3 pb-1 border-b border-slate-800/80">
                            <div className="flex items-center gap-2">
                                <button
                                    type="button"
                                    onClick={() => setActiveMainTab('operacional')}
                                    className={`flex items-center gap-2.5 px-4 py-2 rounded-xl text-xs font-bold transition-all shadow-sm cursor-pointer ${activeMainTab === 'operacional'
                                            ? (theme === 'original'
                                                ? 'bg-gradient-to-r from-cyan-600 to-indigo-600 text-white shadow-cyan-900/40 ring-1 ring-cyan-400/50'
                                                : theme === 'matrix100'
                                                    ? 'bg-green-950 border border-green-400 text-green-300 matrix-glow-100 font-mono'
                                                    : 'bg-emerald-600 text-slate-950 font-extrabold shadow-lg shadow-emerald-950/40 ring-1 ring-emerald-400')
                                            : 'bg-slate-900/70 hover:bg-slate-800 text-slate-400 hover:text-slate-200 border border-slate-800'
                                        }`}
                                >
                                    <i className="fas fa-crosshairs text-sm"></i>
                                    <span>🎯 Operação Hunter</span>
                                    <span className="px-2 py-0.5 rounded-full text-[10px] bg-black/50 border border-slate-700/80 font-mono">
                                        {applications.length}
                                    </span>
                                </button>

                                <button
                                    type="button"
                                    onClick={() => setActiveMainTab('analitico')}
                                    className={`flex items-center gap-2.5 px-4 py-2 rounded-xl text-xs font-bold transition-all shadow-sm cursor-pointer ${activeMainTab === 'analitico'
                                            ? (theme === 'original'
                                                ? 'bg-gradient-to-r from-cyan-600 to-indigo-600 text-white shadow-cyan-900/40 ring-1 ring-cyan-400/50'
                                                : theme === 'matrix100'
                                                    ? 'bg-green-950 border border-green-400 text-green-300 matrix-glow-100 font-mono'
                                                    : 'bg-emerald-600 text-slate-950 font-extrabold shadow-lg shadow-emerald-950/40 ring-1 ring-emerald-400')
                                            : 'bg-slate-900/70 hover:bg-slate-800 text-slate-400 hover:text-slate-200 border border-slate-800'
                                        }`}
                                >
                                    <i className="fas fa-chart-line text-sm"></i>
                                    <span>📊 Painel Analítico & Métricas</span>
                                    <span className="px-2 py-0.5 rounded-full text-[10px] bg-emerald-950 text-emerald-400 border border-emerald-800 font-mono font-bold">
                                        Taxa {analyticsData.taxaSucesso}%
                                    </span>
                                </button>
                            </div>

                            <div className="flex items-center gap-3 text-xs text-slate-400">
                                <div className="hidden md:flex items-center gap-2">
                                    <span className="w-2 h-2 rounded-full bg-emerald-400"></span>
                                    <span>{realCount} Vagas Reais no Radar</span>
                                    <span className="text-slate-600">•</span>
                                    <span className="text-amber-400 font-semibold">
                                        {applications.filter(a => a.status === 'Requer Revisão').length} aguardando revisão
                                    </span>
                                </div>
                                <button
                                    type="button"
                                    onClick={fetchApplications}
                                    className="flex items-center gap-1.5 px-2.5 py-1 rounded-lg bg-black/40 hover:bg-black/70 border border-slate-800 text-slate-300 hover:text-white text-xs transition-colors cursor-pointer"
                                    title="Sincronizar banco de dados"
                                >
                                    <i className="fas fa-sync-alt text-[10px] text-emerald-400"></i>
                                    <span>Atualizar</span>
                                </button>
                            </div>
                        </div>

                        {/* Visualização Operacional (Quando a aba for 'operacional') */}
                        {activeMainTab === 'operacional' && (
                            <>
                                {/* Control Panel Card */}
                                <div className={`border p-3.5 rounded-xl shadow-md ${t.cardBg} space-y-2.5 transition-all`}>
                                    <div className="flex flex-col md:flex-row md:items-center justify-between gap-2 border-b border-slate-800/80 pb-2">
                                        <div>
                                            <h2 className={`text-sm font-bold flex items-center gap-2 ${t.accentColor}`}>
                                                <i className="fas fa-sliders-h"></i> Parâmetros do Disparo
                                            </h2>
                                            <p className={`text-[11px] ${t.subText}`}>Configure os parâmetros e escolha entre Mapear ou Candidatar.</p>
                                        </div>
                                        <div className="text-[11px] text-slate-400 flex items-center gap-2">
                                            <span className="text-emerald-400 font-bold"><i className="fas fa-shield-alt mr-1"></i>Proteção:</span>
                                            <span>Controle de limite e botão STOP sempre ativos.</span>
                                        </div>
                                    </div>

                                    {/* Selectors */}
                                    <div className="grid grid-cols-1 sm:grid-cols-2 md:grid-cols-4 lg:grid-cols-7 gap-3">
                                        <div>
                                            <label className={`block text-[10px] font-bold uppercase tracking-wider mb-1 ${t.subText}`}>
                                                1. Plataforma
                                            </label>
                                            <select
                                                value={platform}
                                                onChange={(e) => setPlatform(e.target.value)}
                                                disabled={isRunning}
                                                className={`w-full border text-xs rounded-lg px-2.5 py-1.5 focus:outline-none ${t.inputBg}`}
                                            >
                                                <option value="LinkedIn">LinkedIn (Easy Apply)</option>
                                                <option value="Indeed">Indeed (Candidatura Direta)</option>
                                            </select>
                                        </div>

                                        <div>
                                            <label className={`block text-[10px] font-bold uppercase tracking-wider mb-1 ${t.subText}`}>
                                                2. Região / Escopo
                                            </label>
                                            <select
                                                value={scope}
                                                onChange={(e) => {
                                                    const newScope = e.target.value;
                                                    setScope(newScope);
                                                    if (superQueryMode !== 'none' && superQueryMode !== 'custom' && SUPER_PRESETS[superQueryMode]) {
                                                        setCustomQueryText(getSuperPreset(superQueryMode, newScope));
                                                    }
                                                }}
                                                disabled={isRunning}
                                                className={`w-full border text-xs rounded-lg px-2.5 py-1.5 focus:outline-none ${t.inputBg}`}
                                            >
                                                <option value="All">🌐 Todas as Vagas</option>
                                                <option value="National">🇧🇷 Apenas Nacional (Brasil)</option>
                                                <option value="International">🌍 Apenas Internacional (Global)</option>
                                            </select>
                                        </div>

                                        <div>
                                            <label className={`block text-[10px] font-bold uppercase tracking-wider mb-1 ${t.subText}`}>
                                                3. Stack Técnica
                                            </label>
                                            <select
                                                value={targetStack}
                                                onChange={(e) => setTargetStack(e.target.value)}
                                                disabled={isRunning}
                                                className={`w-full border text-xs rounded-lg px-2.5 py-1.5 focus:outline-none ${t.inputBg}`}
                                            >
                                                <option value="Auto">✨ Automático (IA decide)</option>
                                                <option value="React">🟢 Fullstack .NET + React</option>
                                                <option value="Angular">🔴 Fullstack .NET + Angular</option>
                                                <option value="Backend">🔵 Back-End .NET / C#</option>
                                            </select>
                                        </div>

                                        <div>
                                            <label className={`block text-[10px] font-bold uppercase tracking-wider mb-1 ${t.subText}`}>
                                                4. Data da Vaga
                                            </label>
                                            <select
                                                value={datePosted}
                                                onChange={(e) => setDatePosted(e.target.value)}
                                                disabled={isRunning}
                                                className={`w-full border text-xs rounded-lg px-2.5 py-1.5 focus:outline-none ${t.inputBg}`}
                                            >
                                                <option value="all">Qualquer momento</option>
                                                <option value="past24h">Últimas 24 horas (Recentes)</option>
                                                <option value="pastWeek">Última semana</option>
                                                <option value="pastMonth">Último mês</option>
                                            </select>
                                        </div>

                                        <div>
                                            <label className={`block text-[10px] font-bold uppercase tracking-wider mb-1 ${t.subText}`}>
                                                5. Limite por Rodada
                                            </label>
                                            <select
                                                value={maxApplications}
                                                onChange={(e) => setMaxApplications(e.target.value)}
                                                disabled={isRunning}
                                                className={`w-full border text-xs rounded-lg px-2.5 py-1.5 focus:outline-none ${t.inputBg}`}
                                            >
                                                <option value="1">1 vaga (Teste Rápido)</option>
                                                <option value="3">3 vagas (Padrão Recomendado)</option>
                                                <option value="5">5 vagas (Lote Médio)</option>
                                                <option value="10">10 vagas (Lote Máximo)</option>
                                            </select>
                                        </div>

                                        <div>
                                            <label className={`block text-[10px] font-bold uppercase tracking-wider mb-1 ${t.subText}`}>
                                                6. Modo de Operação
                                            </label>
                                            <select
                                                value={executionMode}
                                                onChange={(e) => setExecutionMode(e.target.value)}
                                                disabled={isRunning}
                                                className={`w-full border text-xs rounded-lg px-2.5 py-1.5 focus:outline-none ${t.inputBg}`}
                                            >
                                                <option value="CaptureOnly">🔍 Apenas Mapear (Seguro)</option>
                                                <option value="Apply">⚡ Mapear & Candidatar</option>
                                            </select>
                                        </div>

                                        <div>
                                            <label className={`block text-[10px] font-bold uppercase tracking-wider mb-1 text-indigo-300 font-extrabold flex items-center justify-between`}>
                                                <span>7. Pág. LinkedIn</span>
                                                {pageNumber > 1 && (
                                                    <span className="text-[9px] bg-indigo-900 text-indigo-200 px-1 rounded">+{ (pageNumber - 1) * 25 }</span>
                                                )}
                                            </label>
                                            <select
                                                value={pageNumber}
                                                onChange={(e) => setPageNumber(parseInt(e.target.value) || 1)}
                                                disabled={isRunning}
                                                className={`w-full border text-xs rounded-lg px-2.5 py-1.5 focus:outline-none ring-1 ring-indigo-500/40 ${t.inputBg}`}
                                                title="Selecione qual página de resultados o robô deve abrir (Página 1 = padrão, Página 2 = vagas 26-50, Página 3 = vagas 51-75, etc.)"
                                            >
                                                <option value="1">📄 Pág. 1 (1 - 25)</option>
                                                <option value="2">📄 Pág. 2 (26 - 50)</option>
                                                <option value="3">📄 Pág. 3 (51 - 75)</option>
                                                <option value="4">📄 Pág. 4 (76 - 100)</option>
                                                <option value="5">📄 Pág. 5 (101 - 125)</option>
                                                <option value="6">📄 Pág. 6 (126 - 150)</option>
                                                <option value="7">📄 Pág. 7 (151 - 175)</option>
                                                <option value="8">📄 Pág. 8 (176 - 200)</option>
                                                <option value="9">📄 Pág. 9 (201 - 225)</option>
                                                <option value="10">📄 Pág. 10 (226 - 250)</option>
                                            </select>
                                        </div>
                                    </div>

                                    {/* Super Filtros Booleanos (LinkedIn Search Engine) */}
                                    <div className="border border-amber-800/40 rounded-xl p-3 bg-black/40 space-y-2">
                                        <div className="flex flex-col sm:flex-row sm:items-center justify-between gap-1.5">
                                            <div className="flex items-center gap-2">
                                                <span className="px-2 py-0.5 rounded bg-amber-950 text-amber-300 border border-amber-700 text-[10px] font-bold flex items-center gap-1">
                                                    <i className="fas fa-bolt text-amber-400"></i>
                                                    <span>Super Filtros</span>
                                                </span>
                                                <h3 className="text-xs font-bold text-slate-200">
                                                    Busca Booleana Avançada no LinkedIn
                                                </h3>
                                                <span className="text-[10px] text-slate-400 hidden md:inline">
                                                    (Injeta operadores AND, OR, NOT e aspas diretamente na barra do LinkedIn)
                                                </span>
                                            </div>
                                            <div className="flex items-center gap-2">
                                                <button
                                                    type="button"
                                                    onClick={() => setShowSuperFilterDetails(!showSuperFilterDetails)}
                                                    className="text-[10px] text-amber-400 hover:text-amber-300 flex items-center gap-1 transition-colors"
                                                >
                                                    <i className={`fas fa-chevron-${showSuperFilterDetails ? 'up' : 'down'}`}></i>
                                                    <span>{showSuperFilterDetails ? 'Recolher Query' : 'Expandir / Ver Query'}</span>
                                                </button>
                                            </div>
                                        </div>

                                        <div className="grid grid-cols-1 lg:grid-cols-12 gap-2.5">
                                            <div className="lg:col-span-5">
                                                <label className="block text-[9.5px] font-bold uppercase tracking-wider mb-1 text-amber-400/90">
                                                    Selecione o Preset de Super Filtro:
                                                </label>
                                                <select
                                                    value={superQueryMode}
                                                    onChange={(e) => handleSuperPresetChange(e.target.value)}
                                                    disabled={isRunning}
                                                    className={`w-full border text-xs rounded-lg px-2.5 py-1.5 focus:outline-none ${t.inputBg} border-amber-800/60 font-semibold text-amber-200`}
                                                >
                                                    <option value="super1">🔥 Super Filtro 1: Full Stack .NET + (React/Angular) + Remoto/Campinas (Estrito)</option>
                                                    <option value="super2">⚡ Super Filtro 2: Full Stack Amplo (.NET/React/Angular) - Remoto/Campinas</option>
                                                    <option value="super3">💻 Super Filtro 3: .NET Backend Puro - Remoto/Campinas</option>
                                                    <option value="super4">⚛️ Super Filtro 4: React Front-End / Web - Remoto/Campinas</option>
                                                    <option value="custom">✏️ Personalizado (Digitar ou colar minha própria query)</option>
                                                    <option value="none">❌ Desativado (Usar filtros padrão das caixas acima)</option>
                                                </select>
                                            </div>

                                            {superQueryMode !== 'none' && showSuperFilterDetails && (
                                                <div className="lg:col-span-7 flex flex-col justify-between">
                                                    <div className="flex items-center justify-between mb-1">
                                                        <span className="text-[9.5px] text-slate-400 font-mono">
                                                            Query exata enviada para a barra de pesquisa do LinkedIn:
                                                        </span>
                                                        <div className="flex items-center gap-2">
                                                            <button
                                                                type="button"
                                                                onClick={handleCopyQuery}
                                                                className="px-2 py-0.5 rounded bg-amber-950 hover:bg-amber-900 text-amber-300 border border-amber-700 text-[9.5px] font-bold transition-all flex items-center gap-1 shadow-sm active:scale-95"
                                                                title="Copiar texto para colar manualmente na busca do LinkedIn"
                                                            >
                                                                <i className={`fas fa-${copiedQuery ? 'check text-emerald-400' : 'copy'}`}></i>
                                                                <span>{copiedQuery ? 'Copiado!' : 'Copiar Query'}</span>
                                                            </button>
                                                            {superQueryMode !== 'custom' && (
                                                                <button
                                                                    type="button"
                                                                    onClick={() => setCustomQueryText(getSuperPreset(superQueryMode, scope))}
                                                                    className="text-[9.5px] text-slate-400 hover:text-slate-200 underline cursor-pointer"
                                                                    title="Restaurar a query original deste preset"
                                                                >
                                                                    Restaurar
                                                                </button>
                                                            )}
                                                        </div>
                                                    </div>
                                                    <textarea
                                                        rows="2"
                                                        value={customQueryText}
                                                        onChange={(e) => {
                                                            setCustomQueryText(e.target.value);
                                                            if (superQueryMode !== 'custom') setSuperQueryMode('custom');
                                                        }}
                                                        disabled={isRunning}
                                                        className="w-full bg-[#040805] border border-amber-900/60 rounded-lg p-2 text-[10.5px] font-mono text-amber-200 focus:outline-none focus:border-amber-500 resize-none shadow-inner"
                                                        placeholder="Digite ou cole sua query booleana aqui..."
                                                    />
                                                </div>
                                            )}
                                        </div>
                                    </div>

                                    {/* Origem da Busca: Parâmetros/Super Filtros vs Links Salvos do LinkedIn */}
                                    <div className="border border-indigo-900/60 rounded-xl p-3 bg-gradient-to-r from-indigo-950/30 via-slate-950/50 to-black/60 space-y-2">
                                        <div className="flex flex-col sm:flex-row sm:items-center justify-between gap-1.5">
                                            <div className="flex items-center gap-2">
                                                <span className="px-2 py-0.5 rounded bg-indigo-950 text-indigo-300 border border-indigo-700 text-[10px] font-bold flex items-center gap-1">
                                                    <i className="fas fa-bookmark text-indigo-400"></i>
                                                    <span>Links & Sugestões</span>
                                                </span>
                                                <h3 className="text-xs font-bold text-slate-200">
                                                    Origem da Pesquisa no LinkedIn
                                                </h3>
                                            </div>
                                            <div className="flex items-center gap-2">
                                                {/* Botões alternadores de origem */}
                                                <div className="flex items-center bg-black/50 p-0.5 rounded-lg border border-slate-800 text-[10.5px]">
                                                    <button
                                                        type="button"
                                                        onClick={() => setSearchSourceType('standard')}
                                                        className={`px-2.5 py-1 rounded-md font-semibold transition-all cursor-pointer flex items-center gap-1.5 ${searchSourceType === 'standard' ? 'bg-amber-600 text-slate-950 font-bold shadow' : 'text-slate-400 hover:text-white'}`}
                                                    >
                                                        <i className="fas fa-sliders-h text-[9px]"></i>
                                                        <span>Filtros / Super Query</span>
                                                    </button>
                                                    <button
                                                        type="button"
                                                        onClick={() => setSearchSourceType('saved_link')}
                                                        className={`px-2.5 py-1 rounded-md font-semibold transition-all cursor-pointer flex items-center gap-1.5 ${searchSourceType === 'saved_link' ? 'bg-indigo-600 text-white font-bold shadow' : 'text-slate-400 hover:text-white'}`}
                                                    >
                                                        <i className="fas fa-star text-[9px] text-amber-300"></i>
                                                        <span>Link Salvo ({savedSearches.length})</span>
                                                    </button>
                                                </div>

                                                <button
                                                    type="button"
                                                    onClick={() => setShowNewSavedSearchModal(true)}
                                                    className="px-2.5 py-1 rounded-lg bg-indigo-950/80 hover:bg-indigo-900 text-indigo-200 border border-indigo-700/80 text-[10.5px] font-bold transition-all flex items-center gap-1 shadow-sm active:scale-95 cursor-pointer"
                                                    title="Cadastrar um novo link personalizado ou sugestão do LinkedIn"
                                                >
                                                    <i className="fas fa-plus text-[9px]"></i>
                                                    <span>Novo Link</span>
                                                </button>
                                            </div>
                                        </div>

                                        {searchSourceType === 'saved_link' && (
                                            <div className="pt-1 space-y-2 animate-fadeIn">
                                                <div className="grid grid-cols-1 md:grid-cols-12 gap-2">
                                                    <div className="md:col-span-8">
                                                        <label className="block text-[9.5px] font-bold uppercase tracking-wider mb-1 text-indigo-300">
                                                            Selecione o Link / Filtro Salvo do LinkedIn:
                                                        </label>
                                                        <select
                                                            value={selectedSavedSearchId}
                                                            onChange={(e) => setSelectedSavedSearchId(e.target.value)}
                                                            disabled={isRunning}
                                                            className={`w-full border text-xs rounded-lg px-2.5 py-1.5 focus:outline-none ${t.inputBg} border-indigo-800/80 font-semibold text-indigo-200`}
                                                        >
                                                            {savedSearches.length === 0 ? (
                                                                <option value="">Nenhum link salvo cadastrado</option>
                                                            ) : (
                                                                savedSearches.map(s => (
                                                                    <option key={s.id} value={s.id}>
                                                                        #{s.id} - {s.title}
                                                                    </option>
                                                                ))
                                                            )}
                                                        </select>
                                                    </div>

                                                    <div className="md:col-span-4 flex items-end gap-1.5">
                                                        {selectedSavedSearchId && (() => {
                                                            const activeItem = savedSearches.find(s => s.id === parseInt(selectedSavedSearchId));
                                                            if (!activeItem) return null;
                                                            return (
                                                                <div className="flex items-center gap-1.5 w-full">
                                                                    <button
                                                                        type="button"
                                                                        onClick={() => handleAddSavedSearchToQueue(activeItem)}
                                                                        disabled={isRunning}
                                                                        className="py-1.5 px-2.5 rounded-lg bg-emerald-950/90 hover:bg-emerald-900 border border-emerald-600/80 text-emerald-300 text-[10.5px] font-extrabold transition-all flex items-center gap-1 shadow-sm active:scale-95 cursor-pointer"
                                                                        title="Adicionar este Link Direto na Fila de Pesquisa Geral"
                                                                    >
                                                                        <i className="fas fa-plus-circle text-[9.5px]"></i>
                                                                        <span>ADD+ Fila</span>
                                                                    </button>
                                                                    <a
                                                                        href={activeItem.searchUrl}
                                                                        target="_blank"
                                                                        rel="noopener noreferrer"
                                                                        className="flex-1 py-1.5 px-2 text-center rounded-lg bg-black/60 hover:bg-slate-900 border border-indigo-700/60 text-indigo-300 text-[10.5px] font-semibold transition-all flex items-center justify-center gap-1"
                                                                        title="Abrir URL exata no navegador"
                                                                    >
                                                                        <i className="fas fa-external-link-alt text-[9px]"></i>
                                                                        <span>Abrir</span>
                                                                    </a>
                                                                    <button
                                                                        type="button"
                                                                        onClick={() => handleCopySavedSearchUrl(activeItem.id, activeItem.searchUrl)}
                                                                        className="py-1.5 px-2.5 rounded-lg bg-black/60 hover:bg-slate-900 border border-indigo-700/60 text-indigo-300 text-[10.5px] font-semibold transition-all flex items-center gap-1"
                                                                        title="Copiar URL"
                                                                    >
                                                                        <i className={`fas fa-${copiedSavedSearchId === activeItem.id ? 'check text-emerald-400' : 'copy'}`}></i>
                                                                        <span>{copiedSavedSearchId === activeItem.id ? 'Copiado!' : 'Copiar'}</span>
                                                                    </button>
                                                                    <button
                                                                        type="button"
                                                                        onClick={() => handleDeleteSavedSearch(activeItem.id, activeItem.title)}
                                                                        className="py-1.5 px-2 rounded-lg bg-rose-950/50 hover:bg-rose-900 border border-rose-800/60 text-rose-300 text-[10.5px] transition-all"
                                                                        title="Excluir este link salvo"
                                                                    >
                                                                        <i className="fas fa-trash-alt"></i>
                                                                    </button>
                                                                </div>
                                                            );
                                                        })()}
                                                    </div>
                                                </div>

                                                {selectedSavedSearchId && (() => {
                                                    const activeItem = savedSearches.find(s => s.id === parseInt(selectedSavedSearchId));
                                                    if (!activeItem) return null;
                                                    return (
                                                        <div className="p-2 rounded-lg bg-[#04060c] border border-indigo-900/60 text-[10.5px] space-y-1">
                                                            {activeItem.description && (
                                                                <div className="text-slate-300">
                                                                    <span className="font-semibold text-indigo-300">Nota:</span> {activeItem.description}
                                                                </div>
                                                            )}
                                                            <div className="flex items-center gap-1 font-mono text-[9.5px] text-slate-400 truncate" title={activeItem.searchUrl}>
                                                                <span className="text-emerald-400 font-bold shrink-0">URL:</span>
                                                                <span className="truncate">{activeItem.searchUrl}</span>
                                                            </div>
                                                            <div className="text-[10px] text-emerald-400/90 font-medium pt-0.5 flex items-center gap-1">
                                                                <i className="fas fa-check-circle text-[9px]"></i>
                                                                <span>O robô navegará diretamente para esta URL no LinkedIn (Easy Apply, sem recriar parâmetros manuais).</span>
                                                            </div>
                                                        </div>
                                                    );
                                                })()}
                                            </div>
                                        )}
                                    </div>

                                    {/* ========================================================================================= */}
                                    {/* FILA DE PESQUISA GERAL / SUPER MAPEAMENTO (ADD+ Caixinhas + Combos + Links Diretos Salvos) */}
                                    {/* ========================================================================================= */}
                                    <div className="border border-emerald-700/60 rounded-xl p-3 bg-gradient-to-r from-emerald-950/35 via-slate-950/70 to-indigo-950/35 space-y-2.5 shadow-inner">
                                        <div className="flex flex-col lg:flex-row lg:items-center justify-between gap-2">
                                            <div className="flex items-center gap-2 flex-wrap">
                                                <span className="px-2 py-0.5 rounded bg-emerald-950 text-emerald-300 border border-emerald-600 text-[10px] font-extrabold flex items-center gap-1 shadow-sm">
                                                    <i className="fas fa-layer-group text-emerald-400"></i>
                                                    <span>SUPER MAPEAMENTO</span>
                                                </span>
                                                <h3 className="text-xs font-extrabold text-white">
                                                    Fila de Pesquisa Geral (Multi-Filtros + Links Diretos do Banco)
                                                </h3>
                                                <span className="text-[10px] text-slate-400 hidden sm:inline">
                                                    Monte sua fila com <b>ADD+</b> ou carregue os principais filtros e links diretos de uma vez!
                                                </span>
                                            </div>

                                            {/* Botões de Ação de Adição e Super Combos */}
                                            <div className="flex flex-wrap items-center gap-1.5">
                                                <button
                                                    type="button"
                                                    onClick={handleAddCurrentToQueue}
                                                    disabled={isRunning}
                                                    className="px-3 py-1 rounded-lg bg-emerald-600 hover:bg-emerald-500 text-slate-950 font-extrabold text-[10.5px] flex items-center gap-1.5 shadow-md shadow-emerald-900/40 active:scale-95 transition-all cursor-pointer"
                                                    title="Adiciona a configuração selecionada atualmente nas caixas acima (seja Super Filtro ou Link Direto Salvo) como uma caixinha na fila"
                                                >
                                                    <i className="fas fa-plus-circle"></i>
                                                    <span>ADD+ (Adicionar Atual)</span>
                                                </button>

                                                <button
                                                    type="button"
                                                    onClick={() => handleLoadSuperCombo('all')}
                                                    disabled={isRunning}
                                                    className="px-2.5 py-1 rounded-lg bg-gradient-to-r from-amber-600 to-orange-600 hover:from-amber-500 hover:to-orange-500 text-slate-950 font-extrabold text-[10.5px] flex items-center gap-1 shadow-md active:scale-95 transition-all cursor-pointer"
                                                    title="Adiciona de uma só vez: Super Filtros 1 a 4 (Nacional + Internacional) + Todos os Links Diretos Salvos no Banco!"
                                                >
                                                    <i className="fas fa-fire"></i>
                                                    <span>🔥 Combo Completo (Filtros Nac/Int + Links Salvos)</span>
                                                </button>

                                                <button
                                                    type="button"
                                                    onClick={() => handleLoadSuperCombo('filters_both')}
                                                    disabled={isRunning}
                                                    className="px-2.5 py-1 rounded-lg bg-amber-950/90 hover:bg-amber-900 text-amber-200 border border-amber-700/80 font-bold text-[10px] flex items-center gap-1 active:scale-95 transition-all cursor-pointer"
                                                    title="Carrega os 4 Super Filtros no escopo Nacional + os 4 no escopo Internacional (8 etapas)"
                                                >
                                                    <i className="fas fa-bolt text-amber-400"></i>
                                                    <span>⚡ Principais Filtros (Nac + Int)</span>
                                                </button>

                                                <button
                                                    type="button"
                                                    onClick={() => handleLoadSuperCombo('filters_nat')}
                                                    disabled={isRunning}
                                                    className="px-2 py-1 rounded-lg bg-slate-900 hover:bg-slate-800 text-emerald-300 border border-emerald-800/70 font-bold text-[10px] flex items-center gap-1 active:scale-95 transition-all cursor-pointer"
                                                    title="Carrega apenas os 4 Super Filtros Nacionais (Brasil)"
                                                >
                                                    <span>🇧🇷 Só Nacionais (4)</span>
                                                </button>

                                                <button
                                                    type="button"
                                                    onClick={() => handleLoadSuperCombo('filters_int')}
                                                    disabled={isRunning}
                                                    className="px-2 py-1 rounded-lg bg-slate-900 hover:bg-slate-800 text-cyan-300 border border-cyan-800/70 font-bold text-[10px] flex items-center gap-1 active:scale-95 transition-all cursor-pointer"
                                                    title="Carrega apenas os 4 Super Filtros Internacionais (Global)"
                                                >
                                                    <span>🌍 Só Internacionais (4)</span>
                                                </button>

                                                <button
                                                    type="button"
                                                    onClick={() => handleLoadSuperCombo('saved_links')}
                                                    disabled={isRunning}
                                                    className="px-2.5 py-1 rounded-lg bg-indigo-950/90 hover:bg-indigo-900 text-indigo-200 border border-indigo-700/80 font-bold text-[10px] flex items-center gap-1 active:scale-95 transition-all cursor-pointer"
                                                    title="Adiciona todos os Links Diretos salvos no banco de dados na fila de uma vez"
                                                >
                                                    <i className="fas fa-link text-indigo-400"></i>
                                                    <span>🔗 + Todos Links Diretos ({savedSearches.length})</span>
                                                </button>

                                                {huntQueue.length > 0 && (
                                                    <button
                                                        type="button"
                                                        onClick={handleClearQueue}
                                                        disabled={isRunning}
                                                        className="px-2 py-1 rounded-lg bg-rose-950/70 hover:bg-rose-900 text-rose-300 border border-rose-800/70 font-bold text-[10px] flex items-center gap-1 active:scale-95 transition-all cursor-pointer"
                                                        title="Limpar todas as caixinhas da fila"
                                                    >
                                                        <i className="fas fa-trash-alt text-[9px]"></i>
                                                        <span>Limpar ({huntQueue.length})</span>
                                                    </button>
                                                )}
                                            </div>
                                        </div>

                                        {/* Caixinhas da Fila */}
                                        {huntQueue.length === 0 ? (
                                            <div className="p-2.5 rounded-lg bg-black/50 border border-dashed border-slate-800 text-center text-[11px] text-slate-400">
                                                <i className="fas fa-list-ol mr-1.5 text-emerald-400"></i>
                                                Sua fila de Pesquisa Geral está vazia. Configure um filtro ou Link Salvo acima e clique em <b className="text-emerald-300">ADD+</b>, ou clique em <b className="text-amber-300">🔥 Combo Completo</b> para carregar os principais filtros + links diretos de uma vez!
                                            </div>
                                        ) : (
                                            <div className="grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-3 xl:grid-cols-4 gap-2 max-h-52 overflow-y-auto pr-1">
                                                {huntQueue.map((item, idx) => (
                                                    <div
                                                        key={item.uid}
                                                        className={`p-2 rounded-lg border flex flex-col justify-between gap-1.5 relative group transition-all ${item.itemType === 'saved_link'
                                                            ? 'bg-indigo-950/40 border-indigo-700/70 hover:border-indigo-500'
                                                            : 'bg-slate-950/80 border-amber-800/60 hover:border-amber-500'
                                                            }`}
                                                    >
                                                        <div className="flex items-start justify-between gap-1.5">
                                                            <div className="flex items-center gap-1 flex-wrap">
                                                                <span className="px-1.5 py-0.5 rounded bg-black/80 text-slate-300 font-mono text-[9.5px] font-bold border border-slate-700">
                                                                    #{idx + 1}
                                                                </span>
                                                                <span className={`px-1.5 py-0.5 rounded text-[9px] font-extrabold ${item.itemType === 'saved_link'
                                                                    ? 'bg-indigo-900/90 text-indigo-200 border border-indigo-600'
                                                                    : 'bg-amber-950 text-amber-300 border border-amber-700'
                                                                    }`}>
                                                                    {item.itemBadge}
                                                                </span>
                                                                <span className="px-1.5 py-0.5 rounded bg-slate-900 text-slate-300 text-[9px] font-semibold border border-slate-800">
                                                                    {item.scopeLabel}
                                                                </span>
                                                            </div>
                                                            <button
                                                                type="button"
                                                                onClick={() => handleRemoveFromQueue(item.uid)}
                                                                disabled={isRunning}
                                                                className="text-slate-500 hover:text-rose-400 text-xs px-1 transition-colors cursor-pointer"
                                                                title="Remover esta etapa da fila"
                                                            >
                                                                <i className="fas fa-times"></i>
                                                            </button>
                                                        </div>

                                                        <div className="text-[10.5px] font-bold text-slate-100 truncate" title={item.itemTitle}>
                                                            {item.itemTitle}
                                                        </div>

                                                        <div className="flex items-center justify-between text-[9.5px] text-slate-400 pt-1 border-t border-slate-800/80">
                                                            <span>
                                                                <i className="fas fa-file-alt mr-1 text-indigo-400"></i>
                                                                Pág. {item.options.pageNumber} | Máx: {item.options.maxApplications}
                                                            </span>
                                                            <span className={item.options.mode === 'Apply' ? 'text-amber-300 font-bold' : 'text-emerald-300 font-semibold'}>
                                                                {item.options.mode === 'Apply' ? '⚡ Candidatar' : '🔍 Só Mapear'}
                                                            </span>
                                                        </div>
                                                    </div>
                                                ))}
                                            </div>
                                        )}
                                    </div>

                                    {/* Buttons */}
                                    <div className="pt-1.5 flex flex-wrap items-center justify-between gap-3 border-t border-slate-800/80">
                                        <div className={`text-[11px] ${t.subText}`}>
                                            {executionMode === 'CaptureOnly' ? (
                                                <span className="text-emerald-400 font-medium">
                                                    <i className="fas fa-info-circle mr-1"></i>Modo Leitura Seguro: O robô extrai requisitos e salva com o link direto sem submeter nada.
                                                </span>
                                            ) : (
                                                <span className="text-amber-400 font-medium">
                                                    <i className="fas fa-bolt mr-1"></i>Modo Candidatura: O robô processará até {maxApplications} vaga(s) por etapa com delays humanos.
                                                </span>
                                            )}
                                        </div>

                                        <div className="flex flex-wrap items-center gap-2">
                                            {isRunning ? (
                                                <button
                                                    onClick={handleStopHunt}
                                                    className="px-5 py-2 rounded-xl font-bold text-xs bg-rose-600 hover:bg-rose-500 text-white flex items-center gap-2 shadow-lg shadow-rose-600/30 animate-pulse transition-all cursor-pointer"
                                                >
                                                    <i className="fas fa-hand-paper"></i> PARAR AUTOMAÇÃO (STOP)
                                                </button>
                                            ) : (
                                                <>
                                                    <button
                                                        onClick={handleStartHunt}
                                                        disabled={loading}
                                                        className={`px-4 py-2 rounded-xl font-bold text-xs flex items-center gap-2 active:scale-95 transition-all cursor-pointer ${t.btnPrimary}`}
                                                        title="Executar apenas o filtro único selecionado atualmente"
                                                    >
                                                        <i className="fas fa-play"></i> Iniciar Único {pageNumber > 1 ? `(Pág. ${pageNumber})` : ''}
                                                    </button>

                                                    <button
                                                        onClick={handleStartBatchHunt}
                                                        disabled={loading || huntQueue.length === 0}
                                                        className={`px-6 py-2 rounded-xl font-extrabold text-xs flex items-center gap-2 transition-all shadow-lg ${huntQueue.length > 0
                                                            ? 'bg-gradient-to-r from-amber-500 via-orange-500 to-emerald-500 hover:from-amber-400 hover:to-emerald-400 text-slate-950 shadow-amber-500/25 active:scale-95 cursor-pointer'
                                                            : 'bg-slate-900 border border-slate-800 text-slate-600 cursor-not-allowed'
                                                            }`}
                                                        title="Disparar a Pesquisa Geral percorrendo todas as caixinhas adicionadas na fila acima!"
                                                    >
                                                        <i className="fas fa-rocket"></i>
                                                        <span>PESQUISA GERAL ({huntQueue.length} {huntQueue.length === 1 ? 'Etapa' : 'Etapas'})</span>
                                                    </button>
                                                </>
                                            )}

                                            <button
                                                onClick={() => setShowVideoModal(true)}
                                                disabled={!videoStatus.exists}
                                                className={`px-4 py-2 rounded-xl text-xs font-bold flex items-center gap-2 border transition-all ${videoStatus.exists
                                                    ? 'bg-purple-950/80 border-purple-500 text-purple-300 hover:bg-purple-900 shadow-md cursor-pointer active:scale-95'
                                                    : 'bg-black/30 border-slate-800 text-slate-600 cursor-not-allowed'
                                                    }`}
                                                title={videoStatus.exists ? "Assistir gravação da aplicação" : "Nenhum vídeo gravado ainda"}
                                            >
                                                <i className="fas fa-video"></i>
                                                <span>Vídeo da Aplicação</span>
                                                {videoStatus.exists && (
                                                    <span className="w-2 h-2 rounded-full bg-emerald-400 animate-pulse"></span>
                                                )}
                                            </button>

                                            <button
                                                onClick={handleClearDb}
                                                disabled={isRunning}
                                                title="Limpar tabela do banco"
                                                className="px-3 py-2 rounded-xl text-slate-400 hover:text-rose-400 bg-black/40 border border-slate-800 hover:border-rose-900 transition-colors"
                                            >
                                                <i className="fas fa-trash-alt"></i>
                                            </button>
                                        </div>
                                    </div>
                                </div>

                                {/* Grid: Tabela + Console */}
                                <div className="grid grid-cols-1 xl:grid-cols-12 gap-3.5">
                                    {/* Tabela de Vagas (Compacta) */}
                                    <div className={`xl:col-span-8 2xl:col-span-8 border rounded-xl p-3 shadow-md flex flex-col ${t.cardBg}`}>
                                        <div className="flex flex-col sm:flex-row sm:items-center justify-between gap-2 mb-2 border-b border-slate-800/80 pb-2">
                                            <div className="flex items-center gap-2">
                                                <i className={`fas fa-database ${t.accentColor}`}></i>
                                                <h3 className="font-bold text-xs uppercase tracking-wider">
                                                    Vagas Registradas ({filteredApplications.length})
                                                </h3>
                                            </div>

                                            {/* Tabs: Todos, Reais, POC, Diagnósticos */}
                                            <div className="flex items-center bg-black/40 p-0.5 rounded-lg border border-slate-800/80 text-[10px]">
                                                <button
                                                    onClick={() => setListFilter('all')}
                                                    className={`px-2 py-0.5 rounded transition-all ${listFilter === 'all' ? 'bg-slate-700 text-white font-bold' : 'text-slate-400 hover:text-slate-200'
                                                        }`}
                                                >
                                                    Todas ({applications.length})
                                                </button>
                                                <button
                                                    onClick={() => setListFilter('real')}
                                                    className={`px-2 py-0.5 rounded transition-all ${listFilter === 'real' && quickStatusFilter !== 'Candidatada' ? 'bg-emerald-600 text-slate-950 font-bold' : 'text-slate-400 hover:text-emerald-400'
                                                        }`}
                                                >
                                                    Reais Ao Vivo ({realCount})
                                                </button>
                                                <button
                                                    type="button"
                                                    onClick={() => {
                                                        setListFilter('real');
                                                        setQuickStatusFilter('Candidatada');
                                                        setGridSearch('');
                                                        setQuickStackFilter('all');
                                                        setColumnFilters({});
                                                    }}
                                                    className={`px-2 py-0.5 rounded transition-all flex items-center gap-1 font-bold cursor-pointer ${listFilter === 'real' && quickStatusFilter === 'Candidatada'
                                                        ? 'bg-emerald-500 text-slate-950 shadow-md ring-1 ring-emerald-300'
                                                        : 'bg-emerald-950/70 text-emerald-300 hover:bg-emerald-900 border border-emerald-700/80'
                                                        }`}
                                                    title="Filtrar com 1 clique apenas as 19 vagas reais candidatadas com sucesso (Fifit Fifit)"
                                                >
                                                    <span>🟢 {realCandidatasList.length} Reais Efetivadas</span>
                                                </button>
                                                <button
                                                    onClick={() => setListFilter('sim')}
                                                    className={`px-2 py-0.5 rounded transition-all ${listFilter === 'sim' ? 'bg-amber-600 text-slate-950 font-bold' : 'text-slate-400 hover:text-amber-400'
                                                        }`}
                                                >
                                                    POC Testes ({simCount})
                                                </button>
                                                <button
                                                    onClick={() => setListFilter('diagnostics')}
                                                    className={`px-2 py-0.5 rounded transition-all flex items-center gap-1 ${listFilter === 'diagnostics' ? 'bg-purple-600 text-white font-bold' : 'text-slate-400 hover:text-purple-300'
                                                        }`}
                                                >
                                                    <i className="fas fa-brain text-[8.5px]"></i>
                                                    <span>Diagnósticos IA ({diagnostics.length})</span>
                                                </button>
                                                <button
                                                    onClick={() => setListFilter('queries')}
                                                    className={`px-2 py-0.5 rounded transition-all flex items-center gap-1 ${listFilter === 'queries' ? 'bg-cyan-600 text-white font-bold' : 'text-slate-400 hover:text-cyan-300'
                                                        }`}
                                                >
                                                    <i className="fas fa-history text-[8.5px]"></i>
                                                    <span>Histórico de Buscas ({queryDateFilter || querySearchText || queryScopeFilter !== 'all' ? `${filteredQueries.length}/${queries.length}` : queries.length})</span>
                                                </button>
                                                <button
                                                    onClick={() => setListFilter('audit')}
                                                    className={`px-2 py-0.5 rounded transition-all flex items-center gap-1 ${listFilter === 'audit' ? 'bg-amber-600 text-slate-950 font-bold' : 'text-slate-400 hover:text-amber-400'
                                                        }`}
                                                >
                                                    <i className="fas fa-filter text-[8.5px]"></i>
                                                    <span>Auditoria & Filtros ({auditLogs.length})</span>
                                                </button>
                                                <button
                                                    onClick={() => setListFilter('saved_searches')}
                                                    className={`px-2 py-0.5 rounded transition-all flex items-center gap-1 ${listFilter === 'saved_searches' ? 'bg-indigo-600 text-white font-bold shadow' : 'text-slate-400 hover:text-indigo-300'
                                                        }`}
                                                >
                                                    <i className="fas fa-bookmark text-[8.5px]"></i>
                                                    <span>Links Salvos ({savedSearches.length})</span>
                                                </button>
                                            </div>
                                        </div>

                                        {/* Barra de Pesquisa Rápida e Filtros de Linha */}
                                        {(listFilter === 'all' || listFilter === 'real' || listFilter === 'sim') && (
                                            <div className="flex flex-col sm:flex-row items-stretch sm:items-center gap-2 mb-2 p-2 rounded-xl bg-black/40 border border-slate-800/80">
                                                {/* Campo de Busca Rápida */}
                                                <div className="relative flex-1 min-w-[220px]">
                                                    <i className="fas fa-search absolute left-2.5 top-1/2 -translate-y-1/2 text-slate-500 text-xs pointer-events-none"></i>
                                                    <input
                                                        type="text"
                                                        value={gridSearch}
                                                        onChange={(e) => setGridSearch(e.target.value)}
                                                        placeholder="Pesquisar por ID (#1029), descrição da vaga, cargo, empresa, requisitos..."
                                                        className="w-full bg-slate-950 border border-slate-700 focus:border-emerald-500 rounded-lg pl-8 pr-7 py-1 text-xs text-slate-100 placeholder-slate-500 focus:outline-none focus:ring-1 focus:ring-emerald-500/40 font-sans"
                                                    />
                                                    {gridSearch && (
                                                        <button
                                                            type="button"
                                                            onClick={() => setGridSearch('')}
                                                            className="absolute right-2 top-1/2 -translate-y-1/2 text-slate-400 hover:text-white p-0.5 rounded cursor-pointer text-xs"
                                                            title="Limpar texto de pesquisa"
                                                        >
                                                            <i className="fas fa-times-circle"></i>
                                                        </button>
                                                    )}
                                                </div>

                                                {/* Dropdowns Rápidos */}
                                                <div className="flex items-center gap-2 shrink-0 flex-wrap">
                                                    <div className="flex items-center gap-1.5">
                                                        <span className="text-[10px] text-slate-400 font-semibold uppercase">Status:</span>
                                                        <select
                                                            value={quickStatusFilter}
                                                            onChange={(e) => setQuickStatusFilter(e.target.value)}
                                                            className="bg-slate-950 border border-slate-700 rounded-lg px-2 py-1 text-xs text-slate-200 focus:outline-none focus:border-emerald-500 cursor-pointer font-sans"
                                                        >
                                                            <option value="all">Todos ({tabFilteredApplications.length})</option>
                                                            <option value="Candidatada">Candidatada ({tabFilteredApplications.filter(a => a.status === 'Candidatada').length})</option>
                                                            <option value="Requer Revisão">Requer Revisão ({tabFilteredApplications.filter(a => a.status === 'Requer Revisão').length})</option>
                                                            <option value="Trancada">Trancadas ({tabFilteredApplications.filter(a => a.status === 'Trancada' || a.status === 'Encerrada').length})</option>
                                                            <option value="Capturada">Capturada ({tabFilteredApplications.filter(a => a.status === 'Capturada').length})</option>
                                                        </select>
                                                    </div>

                                                    <div className="flex items-center gap-1.5">
                                                        <span className="text-[10px] text-slate-400 font-semibold uppercase">Stack:</span>
                                                        <select
                                                            value={quickStackFilter}
                                                            onChange={(e) => setQuickStackFilter(e.target.value)}
                                                            className="bg-slate-950 border border-slate-700 rounded-lg px-2 py-1 text-xs text-slate-200 focus:outline-none focus:border-emerald-500 cursor-pointer font-sans"
                                                        >
                                                            <option value="all">Todas as Stacks</option>
                                                            <option value="DotNet_React">.NET + React</option>
                                                            <option value="DotNet_Angular">.NET + Angular</option>
                                                            <option value="DotNet_Backend">.NET Backend</option>
                                                        </select>
                                                    </div>

                                                    <button
                                                        type="button"
                                                        onClick={() => {
                                                            setListFilter('real');
                                                            setQuickStatusFilter('Candidatada');
                                                            setGridSearch('');
                                                            setQuickStackFilter('all');
                                                            setColumnFilters({});
                                                        }}
                                                        className={`px-2 py-1 rounded-lg text-[10px] font-bold transition-all flex items-center gap-1 cursor-pointer ${listFilter === 'real' && quickStatusFilter === 'Candidatada'
                                                            ? 'bg-emerald-500 text-slate-950 font-black ring-1 ring-emerald-300 shadow-sm'
                                                            : 'bg-emerald-950/70 hover:bg-emerald-900 border border-emerald-700/80 text-emerald-300'
                                                            }`}
                                                        title="Filtro rápido: Apenas as 19 vagas reais candidatadas com sucesso"
                                                    >
                                                        <span>🟢 {realCandidatasList.length} Fifit Fifit</span>
                                                    </button>

                                                    {(gridSearch || quickStatusFilter !== 'all' || quickStackFilter !== 'all' || Object.keys(columnFilters).length > 0) && (
                                                        <button
                                                            type="button"
                                                            onClick={clearAllFilters}
                                                            className="px-2 py-1 rounded-lg bg-rose-950/60 hover:bg-rose-900 border border-rose-800/80 text-rose-300 text-[10px] font-bold transition-all flex items-center gap-1 cursor-pointer"
                                                            title="Limpar pesquisa e todos os filtros"
                                                        >
                                                            <i className="fas fa-trash-alt text-[9px]"></i>
                                                            <span>Resetar</span>
                                                        </button>
                                                    )}

                                                    <span className="text-[10px] font-mono px-2 py-1 rounded bg-black/60 border border-slate-800 text-emerald-400 font-bold whitespace-nowrap">
                                                        {filteredApplications.length} vaga(s)
                                                    </span>
                                                </div>
                                            </div>
                                        )}

                                        {/* Barra de Filtros Ativos (Estilo Excel) */}
                                        {hasActiveFilters && (listFilter === 'all' || listFilter === 'real' || listFilter === 'sim') && (
                                            <div className="flex flex-wrap items-center gap-1.5 py-1.5 px-2.5 mb-2.5 rounded-lg bg-emerald-950/40 border border-emerald-800/60 text-[10px]">
                                                <span className="text-emerald-400 font-bold flex items-center gap-1.5 shrink-0">
                                                    <i className="fas fa-filter text-[9px]"></i>
                                                    Filtros Ativos ({filteredApplications.length} de {tabFilteredApplications.length}):
                                                </span>
                                                {columnFilters.tipo && columnFilters.tipo.length > 0 && (
                                                    <span className="inline-flex items-center gap-1 px-2 py-0.5 rounded-full bg-emerald-900/60 text-emerald-300 border border-emerald-700 text-[9.5px]">
                                                        Tipo: {columnFilters.tipo.join(', ')}
                                                        <button type="button" onClick={() => clearColumnFilter('tipo')} className="hover:text-white ml-0.5 font-bold">✕</button>
                                                    </span>
                                                )}
                                                {columnFilters.createdAt && (
                                                    <span className="inline-flex items-center gap-1 px-2 py-0.5 rounded-full bg-emerald-900/60 text-emerald-300 border border-emerald-700 text-[9.5px]">
                                                        Criado: {columnFilters.createdAt === 'today' ? 'Hoje' : columnFilters.createdAt === '24h' ? 'Últimas 24h' : 'Últimos 7 dias'}
                                                        <button type="button" onClick={() => clearColumnFilter('createdAt')} className="hover:text-white ml-0.5 font-bold">✕</button>
                                                    </span>
                                                )}
                                                {columnFilters.appliedAt && columnFilters.appliedAt.length > 0 && (
                                                    <span className="inline-flex items-center gap-1 px-2 py-0.5 rounded-full bg-emerald-900/60 text-emerald-300 border border-emerald-700 text-[9.5px]">
                                                        Candidatura: {columnFilters.appliedAt.join(', ')}
                                                        <button type="button" onClick={() => clearColumnFilter('appliedAt')} className="hover:text-white ml-0.5 font-bold">✕</button>
                                                    </span>
                                                )}
                                                {columnFilters.platform && columnFilters.platform.length > 0 && (
                                                    <span className="inline-flex items-center gap-1 px-2 py-0.5 rounded-full bg-emerald-900/60 text-emerald-300 border border-emerald-700 text-[9.5px]">
                                                        Plat: {columnFilters.platform.join(', ')}
                                                        <button type="button" onClick={() => clearColumnFilter('platform')} className="hover:text-white ml-0.5 font-bold">✕</button>
                                                    </span>
                                                )}
                                                {columnFilters.status && columnFilters.status.length > 0 && (
                                                    <span className="inline-flex items-center gap-1 px-2 py-0.5 rounded-full bg-emerald-900/60 text-emerald-300 border border-emerald-700 text-[9.5px]">
                                                        Status: {columnFilters.status.join(', ')}
                                                        <button type="button" onClick={() => clearColumnFilter('status')} className="hover:text-white ml-0.5 font-bold">✕</button>
                                                    </span>
                                                )}
                                                {columnFilters.titleCompany && (
                                                    <span className="inline-flex items-center gap-1 px-2 py-0.5 rounded-full bg-emerald-900/60 text-emerald-300 border border-emerald-700 text-[9.5px]">
                                                        Busca: "{columnFilters.titleCompany}"
                                                        <button type="button" onClick={() => clearColumnFilter('titleCompany')} className="hover:text-white ml-0.5 font-bold">✕</button>
                                                    </span>
                                                )}
                                                {columnFilters.detectedStack && columnFilters.detectedStack.length > 0 && (
                                                    <span className="inline-flex items-center gap-1 px-2 py-0.5 rounded-full bg-emerald-900/60 text-emerald-300 border border-emerald-700 text-[9.5px]">
                                                        Stack: {columnFilters.detectedStack.map(s => s.replace('DotNet_', '.NET ')).join(', ')}
                                                        <button type="button" onClick={() => clearColumnFilter('detectedStack')} className="hover:text-white ml-0.5 font-bold">✕</button>
                                                    </span>
                                                )}
                                                {columnFilters.resumeUsed && columnFilters.resumeUsed.length > 0 && (
                                                    <span className="inline-flex items-center gap-1 px-2 py-0.5 rounded-full bg-emerald-900/60 text-emerald-300 border border-emerald-700 text-[9.5px]">
                                                        CV: {columnFilters.resumeUsed.join(', ')}
                                                        <button type="button" onClick={() => clearColumnFilter('resumeUsed')} className="hover:text-white ml-0.5 font-bold">✕</button>
                                                    </span>
                                                )}
                                                <button
                                                    type="button"
                                                    onClick={clearAllFilters}
                                                    className="ml-auto text-amber-400 hover:text-amber-300 font-bold underline cursor-pointer shrink-0"
                                                >
                                                    Limpar Todos
                                                </button>
                                            </div>
                                        )}

                                        {/* Barra de Filtros Dedicada para Histórico de Buscas */}
                                        {listFilter === 'queries' && (
                                            <div className="flex flex-col sm:flex-row items-stretch sm:items-center justify-between gap-2.5 mb-2.5 p-2.5 rounded-xl bg-cyan-950/25 border border-cyan-800/40 backdrop-blur-sm shadow-inner">
                                                {/* Lado Esquerdo: Seletor de Data + Presets Rápidos */}
                                                <div className="flex items-center gap-2 flex-wrap">
                                                    <div className="flex items-center gap-2 bg-black/50 px-2.5 py-1 rounded-lg border border-cyan-700/60 shadow-sm">
                                                        <i className="far fa-calendar-alt text-cyan-400 text-xs"></i>
                                                        <label className="text-[10.5px] text-cyan-300 font-bold uppercase tracking-wider cursor-pointer" htmlFor="query-date-input">
                                                            Data:
                                                        </label>
                                                        <input
                                                            id="query-date-input"
                                                            type="date"
                                                            value={queryDateFilter}
                                                            onChange={(e) => setQueryDateFilter(e.target.value)}
                                                            className="bg-slate-950 border border-cyan-700/70 focus:border-cyan-400 rounded px-2 py-0.5 text-xs text-cyan-100 focus:outline-none font-mono cursor-pointer transition-colors"
                                                            title="Selecione uma data para filtrar o histórico"
                                                        />
                                                        {queryDateFilter && (
                                                            <button
                                                                type="button"
                                                                onClick={() => setQueryDateFilter('')}
                                                                className="text-slate-400 hover:text-white p-0.5 rounded cursor-pointer text-xs"
                                                                title="Limpar filtro de data"
                                                            >
                                                                <i className="fas fa-times-circle"></i>
                                                            </button>
                                                        )}
                                                    </div>

                                                    {/* Presets Rápidos de Data */}
                                                    <div className="flex items-center gap-1">
                                                        <button
                                                            type="button"
                                                            onClick={() => {
                                                                const d = new Date();
                                                                const y = d.getFullYear();
                                                                const m = String(d.getMonth() + 1).padStart(2, '0');
                                                                const day = String(d.getDate()).padStart(2, '0');
                                                                setQueryDateFilter(`${y}-${m}-${day}`);
                                                            }}
                                                            className={`px-2 py-1 rounded text-[10px] font-bold border transition-all cursor-pointer ${
                                                                queryDateFilter === (() => {
                                                                    const d = new Date();
                                                                    return `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, '0')}-${String(d.getDate()).padStart(2, '0')}`;
                                                                })()
                                                                    ? 'bg-cyan-600 text-white border-cyan-400 shadow-[0_0_10px_rgba(6,182,212,0.4)]'
                                                                    : 'bg-black/40 text-cyan-300 border-cyan-900/60 hover:bg-cyan-950 hover:text-white'
                                                            }`}
                                                        >
                                                            📅 Hoje
                                                        </button>
                                                        <button
                                                            type="button"
                                                            onClick={() => {
                                                                const d = new Date();
                                                                d.setDate(d.getDate() - 1);
                                                                const y = d.getFullYear();
                                                                const m = String(d.getMonth() + 1).padStart(2, '0');
                                                                const day = String(d.getDate()).padStart(2, '0');
                                                                setQueryDateFilter(`${y}-${m}-${day}`);
                                                            }}
                                                            className={`px-2 py-1 rounded text-[10px] font-bold border transition-all cursor-pointer ${
                                                                queryDateFilter === (() => {
                                                                    const d = new Date();
                                                                    d.setDate(d.getDate() - 1);
                                                                    return `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, '0')}-${String(d.getDate()).padStart(2, '0')}`;
                                                                })()
                                                                    ? 'bg-cyan-600 text-white border-cyan-400 shadow-[0_0_10px_rgba(6,182,212,0.4)]'
                                                                    : 'bg-black/40 text-cyan-300 border-cyan-900/60 hover:bg-cyan-950 hover:text-white'
                                                            }`}
                                                        >
                                                            ⏪ Ontem
                                                        </button>
                                                        {queryDateFilter && (
                                                            <button
                                                                type="button"
                                                                onClick={() => setQueryDateFilter('')}
                                                                className="px-2 py-1 rounded text-[10px] font-semibold border border-slate-700 bg-slate-900/60 text-slate-300 hover:text-white hover:bg-slate-800 transition-all cursor-pointer"
                                                            >
                                                                🔄 Todas as Datas
                                                            </button>
                                                        )}
                                                    </div>

                                                    {/* Dropdown Escopo */}
                                                    <div className="flex items-center gap-1 bg-black/40 px-2 py-1 rounded-lg border border-cyan-800/40">
                                                        <span className="text-[10px] text-cyan-400 font-semibold uppercase">Escopo:</span>
                                                        <select
                                                            value={queryScopeFilter}
                                                            onChange={(e) => setQueryScopeFilter(e.target.value)}
                                                            className="bg-slate-950 border border-cyan-800/60 rounded px-1.5 py-0.5 text-xs text-cyan-200 focus:outline-none cursor-pointer"
                                                        >
                                                            <option value="all">Todos</option>
                                                            <option value="National">🇧🇷 Nacional</option>
                                                            <option value="International">🌐 Internacional</option>
                                                        </select>
                                                    </div>
                                                </div>

                                                {/* Lado Direito: Busca textual + Contador + Botão Limpar */}
                                                <div className="flex items-center gap-2 flex-1 justify-end min-w-[220px]">
                                                    <div className="relative w-full max-w-xs">
                                                        <i className="fas fa-search absolute left-2.5 top-1/2 -translate-y-1/2 text-cyan-500/70 text-xs pointer-events-none"></i>
                                                        <input
                                                            type="text"
                                                            value={querySearchText}
                                                            onChange={(e) => setQuerySearchText(e.target.value)}
                                                            placeholder="Pesquisar stack, query ou url..."
                                                            className="w-full bg-slate-950 border border-cyan-800/60 focus:border-cyan-400 rounded-lg pl-8 pr-7 py-1 text-xs text-slate-100 placeholder-slate-500 focus:outline-none focus:ring-1 focus:ring-cyan-500/40 font-sans"
                                                        />
                                                        {querySearchText && (
                                                            <button
                                                                type="button"
                                                                onClick={() => setQuerySearchText('')}
                                                                className="absolute right-2 top-1/2 -translate-y-1/2 text-slate-400 hover:text-white p-0.5 rounded cursor-pointer text-xs"
                                                            >
                                                                <i className="fas fa-times-circle"></i>
                                                            </button>
                                                        )}
                                                    </div>

                                                    <div className="text-[10.5px] font-mono text-cyan-300 shrink-0 bg-cyan-950/70 border border-cyan-800/80 px-2.5 py-1 rounded-lg">
                                                        Exibindo <strong>{filteredQueries.length}</strong> de <strong>{queries.length}</strong>
                                                    </div>

                                                    <button
                                                        type="button"
                                                        onClick={handleClearQueries}
                                                        className="px-2 py-1 rounded bg-slate-900 hover:bg-rose-950 text-slate-400 hover:text-rose-300 border border-slate-800 hover:border-rose-800 text-[10px] transition-all cursor-pointer flex items-center gap-1 shrink-0"
                                                        title="Limpar histórico de consultas de busca salvas"
                                                    >
                                                        <i className="fas fa-trash-alt text-[9px]"></i>
                                                        <span>Limpar</span>
                                                    </button>
                                                </div>
                                            </div>
                                        )}

                                        {/* Barra Flutuante de Ações em Massa (Batch Actions) */}
                                        {batchSelectedIds.length > 0 && (
                                            <div className="flex flex-col sm:flex-row items-stretch sm:items-center justify-between gap-2.5 mb-2.5 p-2.5 rounded-xl bg-gradient-to-r from-emerald-950/95 via-cyan-950/95 to-slate-950/95 border-2 border-emerald-500/80 shadow-[0_0_20px_rgba(16,185,129,0.25)] animate-fadeIn">
                                                <div className="flex items-center gap-2.5">
                                                    <span className="flex h-3 w-3 relative shrink-0">
                                                        <span className="animate-ping absolute inline-flex h-full w-full rounded-full bg-cyan-400 opacity-75"></span>
                                                        <span className="relative inline-flex rounded-full h-3 w-3 bg-cyan-400"></span>
                                                    </span>
                                                    <div className="flex items-center gap-1.5 text-xs text-white">
                                                        <span className="font-extrabold text-cyan-300 tracking-wider uppercase text-[11px]">Ações em Lote:</span>
                                                        <span className="px-2 py-0.5 rounded-full font-mono font-black bg-cyan-400 text-slate-950 text-xs shadow">
                                                            {batchSelectedIds.length} vaga(s) selecionada(s)
                                                        </span>
                                                    </div>
                                                </div>

                                                {/* Botões de Ação em Massa */}
                                                <div className="flex items-center gap-2 flex-wrap shrink-0">
                                                    {/* 1. DISPARO EM SEQUÊNCIA (INSISTIR / RETRY) */}
                                                    <button
                                                        type="button"
                                                        onClick={handleBatchRetry}
                                                        disabled={isRunning || batchLoading}
                                                        className="px-3 py-1.5 rounded-lg bg-indigo-600 hover:bg-indigo-500 text-white font-extrabold text-xs shadow-md border border-indigo-400 flex items-center gap-1.5 transition-all hover:scale-105 active:scale-95 disabled:opacity-40 disabled:cursor-not-allowed cursor-pointer"
                                                        title="Disparar candidatura automática no Chromium em lote/sequência para as vagas selecionadas"
                                                    >
                                                        {batchLoading ? (
                                                            <>
                                                                <i className="fas fa-spinner fa-spin text-xs"></i>
                                                                <span>Iniciando...</span>
                                                            </>
                                                        ) : (
                                                            <>
                                                                <i className="fas fa-bolt text-amber-300 text-xs animate-bounce"></i>
                                                                <span>⚡ Insistir em Sequência ({batchSelectedIds.length})</span>
                                                            </>
                                                        )}
                                                    </button>

                                                    {/* 2. TRANCAR / ENCERRAR EM MASSA */}
                                                    <button
                                                        type="button"
                                                        onClick={() => handleBatchStatusChange('Trancada')}
                                                        disabled={isRunning || batchLoading}
                                                        className="px-2.5 py-1.5 rounded-lg bg-rose-950 hover:bg-rose-900 text-rose-200 border border-rose-700 font-bold text-xs flex items-center gap-1 transition-all hover:scale-105 active:scale-95 cursor-pointer disabled:opacity-40"
                                                        title="Marcar todas as vagas selecionadas como Trancada"
                                                    >
                                                        <i className="fas fa-lock text-[10px]"></i>
                                                        <span>Trancar ({batchSelectedIds.length})</span>
                                                    </button>

                                                    {/* 3. REQUER REVISÃO EM MASSA */}
                                                    <button
                                                        type="button"
                                                        onClick={() => handleBatchStatusChange('Requer Revisão')}
                                                        disabled={isRunning || batchLoading}
                                                        className="px-2.5 py-1.5 rounded-lg bg-amber-950 hover:bg-amber-900 text-amber-200 border border-amber-600 font-bold text-xs flex items-center gap-1 transition-all hover:scale-105 active:scale-95 cursor-pointer disabled:opacity-40"
                                                        title="Marcar todas as vagas selecionadas como Requer Revisão"
                                                    >
                                                        <i className="fas fa-exclamation-triangle text-[10px]"></i>
                                                        <span>Requer Revisão</span>
                                                    </button>

                                                    {/* 4. MARCAR COMO CAPTURADA */}
                                                    <button
                                                        type="button"
                                                        onClick={() => handleBatchStatusChange('Capturada')}
                                                        disabled={isRunning || batchLoading}
                                                        className="px-2 py-1.5 rounded-lg bg-blue-950 hover:bg-blue-900 text-blue-200 border border-blue-700 font-bold text-xs flex items-center gap-1 transition-all hover:scale-105 active:scale-95 cursor-pointer disabled:opacity-40"
                                                        title="Restaurar status das vagas selecionadas para Capturada"
                                                    >
                                                        <i className="fas fa-map-pin text-[10px]"></i>
                                                        <span>Capturada</span>
                                                    </button>

                                                    {/* 5. DESMARCAR TODAS */}
                                                    <button
                                                        type="button"
                                                        onClick={() => setBatchSelectedIds([])}
                                                        className="px-2 py-1.5 rounded-lg bg-slate-900 hover:bg-slate-800 text-slate-300 hover:text-white border border-slate-700 text-xs transition-all cursor-pointer flex items-center gap-1"
                                                        title="Desmarcar todas as vagas selecionadas"
                                                    >
                                                        <i className="fas fa-times text-[10px]"></i>
                                                        <span>Desmarcar</span>
                                                    </button>
                                                </div>
                                            </div>
                                        )}

                                        {/* Banner de Vaga em Destaque (ao clicar na linha) */}
                                        {selectedJobId && (
                                            <div className="flex items-center justify-between gap-3 mb-2 px-3 py-1.5 rounded-lg bg-emerald-950/90 border border-emerald-500/80 text-xs text-emerald-200 shadow-[0_0_15px_rgba(16,185,129,0.25)] animate-fadeIn">
                                                <div className="flex items-center gap-2 truncate">
                                                    <span className="flex h-2.5 w-2.5 relative shrink-0">
                                                        <span className="animate-ping absolute inline-flex h-full w-full rounded-full bg-emerald-400 opacity-75"></span>
                                                        <span className="relative inline-flex rounded-full h-2.5 w-2.5 bg-emerald-400"></span>
                                                    </span>
                                                    <span className="font-extrabold text-white text-[11px] shrink-0">🎯 VAGA EM DESTAQUE:</span>
                                                    {(() => {
                                                        const sel = applications.find(a => a.id === selectedJobId);
                                                        return sel ? (
                                                            <div className="flex items-center gap-1.5 truncate text-[11px]">
                                                                <span className="px-1.5 py-0.2 rounded font-mono font-black bg-emerald-400 text-slate-950 shadow">#{sel.id}</span>
                                                                <strong className="text-white truncate">{sel.jobTitle}</strong>
                                                                <span className="text-emerald-300">({sel.company})</span>
                                                                <span className="text-slate-500">•</span>
                                                                <span className="text-slate-300">{sel.location || 'Remoto'}</span>
                                                                <span className="text-slate-500">•</span>
                                                                <span className="text-amber-300 font-semibold">{sel.status}</span>
                                                            </div>
                                                        ) : <span className="font-mono text-emerald-300">#{selectedJobId}</span>;
                                                    })()}
                                                </div>
                                                <div className="flex items-center gap-2 shrink-0">
                                                    {(() => {
                                                        const sel = applications.find(a => a.id === selectedJobId);
                                                        if (!sel || (sel.status !== 'Requer Revisão' && sel.status !== 'Capturada')) return null;
                                                        return (
                                                            <button
                                                                type="button"
                                                                onClick={(e) => { e.stopPropagation(); handleRetryApplication(sel.id, sel.jobTitle); }}
                                                                disabled={isRunning || retryingJobId === sel.id}
                                                                className={`text-[10px] text-white px-2.5 py-0.5 rounded transition-all font-bold shadow-sm cursor-pointer flex items-center gap-1 disabled:opacity-40 disabled:cursor-not-allowed hover:scale-105 active:scale-95 ${
                                                                    sel.status === 'Capturada'
                                                                        ? 'bg-blue-600 hover:bg-blue-500 border border-blue-400'
                                                                        : 'bg-indigo-600 hover:bg-indigo-500 border border-indigo-400'
                                                                }`}
                                                                title="Disparar candidatura automática no Chromium para esta vaga destacada"
                                                            >
                                                                {retryingJobId === sel.id ? (
                                                                    <>
                                                                        <i className="fas fa-spinner fa-spin text-[9px]"></i>
                                                                        <span>{sel.status === 'Capturada' ? 'Candidatando...' : 'Insistindo...'}</span>
                                                                    </>
                                                                ) : (
                                                                    <>
                                                                        <i className={`fas ${sel.status === 'Capturada' ? 'fa-bolt' : 'fa-redo-alt'} text-[9px]`}></i>
                                                                        <span>{sel.status === 'Capturada' ? 'Candidatar / Insistir' : 'Insistir'}</span>
                                                                    </>
                                                                )}
                                                            </button>
                                                        );
                                                    })()}
                                                    <button
                                                        type="button"
                                                        onClick={() => setSelectedJobId(null)}
                                                        className="text-[10px] text-emerald-300 hover:text-white px-2 py-0.5 rounded bg-emerald-900/80 hover:bg-emerald-800 border border-emerald-600/70 transition-all font-semibold shrink-0 cursor-pointer flex items-center gap-1"
                                                        title="Remover destaque da linha"
                                                    >
                                                        <i className="fas fa-times text-[9px]"></i>
                                                        <span>Desmarcar</span>
                                                    </button>
                                                </div>
                                            </div>
                                        )}

                                        <div className="overflow-x-auto overflow-y-auto min-h-[260px] max-h-[380px] custom-scroll relative">
                                            {listFilter === 'queries' ? (
                                                queries.length === 0 ? (
                                                    <div className="text-center py-6 text-slate-500 text-xs">
                                                        Nenhuma consulta de busca registrada até o momento.
                                                    </div>
                                                ) : filteredQueries.length === 0 ? (
                                                    <div className="text-center py-10 text-slate-400 text-xs">
                                                        <i className="fas fa-search text-2xl text-slate-600 mb-2 block"></i>
                                                        <div>Nenhuma consulta encontrada para os filtros selecionados {queryDateFilter ? `(Data: ${queryDateFilter.split('-').reverse().join('/')})` : ''}.</div>
                                                        <div className="mt-2.5">
                                                            <button
                                                                type="button"
                                                                onClick={() => { setQueryDateFilter(''); setQuerySearchText(''); setQueryScopeFilter('all'); }}
                                                                className="px-3 py-1 bg-cyan-900/60 hover:bg-cyan-800 text-cyan-200 border border-cyan-600 rounded-lg text-[10.5px] transition-all cursor-pointer font-semibold"
                                                            >
                                                                Limpar Filtros de Busca
                                                            </button>
                                                        </div>
                                                    </div>
                                                ) : (
                                                    <table className="w-full text-left border-collapse text-xs">
                                                        <thead className="sticky top-0 bg-[#080d0a]/95 backdrop-blur z-10">
                                                            <tr className="border-b border-slate-800/80 text-slate-400 font-semibold uppercase tracking-wider text-[9.5px]">
                                                                <th className="py-1.5 px-2.5 w-[130px]">
                                                                    <div className="flex items-center gap-1 text-cyan-300">
                                                                        <i className="far fa-calendar-alt text-[9.5px]"></i>
                                                                        <span>Data & Horário</span>
                                                                    </div>
                                                                </th>
                                                                <th className="py-1.5 px-2 w-[75px]">Plat</th>
                                                                <th className="py-1.5 px-2 w-[110px]">Escopo</th>
                                                                <th className="py-1.5 px-2 w-[85px]">Stack</th>
                                                                <th className="py-1.5 px-2 w-[90px]">Período</th>
                                                                <th className="py-1.5 px-2 w-[70px]">Cards</th>
                                                                <th className="py-1.5 px-2.5 min-w-[220px]">Parâmetros de Consulta</th>
                                                                <th className="py-1.5 px-2 text-right w-[115px]">Ação</th>
                                                            </tr>
                                                        </thead>
                                                        <tbody className="divide-y divide-slate-800/30">
                                                            {filteredQueries.map((q) => (
                                                                <tr key={q.id} className="hover:bg-slate-800/25 transition-colors">
                                                                    <td className="py-1.5 px-2.5 whitespace-nowrap font-mono text-[10px]">
                                                                        <div className="flex flex-col leading-tight">
                                                                            <span className="text-cyan-300 font-bold flex items-center gap-1">
                                                                                <i className="far fa-calendar text-[8.5px] text-cyan-400/80"></i>
                                                                                {new Date(q.createdAt).toLocaleDateString('pt-BR')}
                                                                            </span>
                                                                            <span className="text-slate-400 text-[9px] flex items-center gap-1 mt-0.5">
                                                                                <i className="far fa-clock text-[8px] text-slate-500"></i>
                                                                                {new Date(q.createdAt).toLocaleTimeString('pt-BR')}
                                                                            </span>
                                                                        </div>
                                                                    </td>
                                                                    <td className="py-1.5 px-2 whitespace-nowrap">
                                                                        {getPlatformBadge(q.platform)}
                                                                    </td>
                                                                    <td className="py-1.5 px-2 whitespace-nowrap">
                                                                        {q.scope === 'National' ? (
                                                                            <span className="px-1.5 py-0.5 rounded bg-emerald-950 text-emerald-300 border border-emerald-800 text-[9px] font-semibold">🇧🇷 Nacional</span>
                                                                        ) : q.scope === 'International' ? (
                                                                            <span className="px-1.5 py-0.5 rounded bg-cyan-950 text-cyan-300 border border-cyan-800 text-[9px] font-semibold">🌐 Internacional</span>
                                                                        ) : (
                                                                            <span className="px-1.5 py-0.5 rounded bg-slate-800 text-slate-300 text-[9px]">Todas</span>
                                                                        )}
                                                                    </td>
                                                                    <td className="py-1.5 px-2 whitespace-nowrap font-mono text-[10px] text-slate-300">
                                                                        {q.targetStack}
                                                                    </td>
                                                                    <td className="py-1.5 px-2 whitespace-nowrap text-[10px] text-slate-400">
                                                                        {q.datePosted === 'past24h' ? 'Últimas 24h' : q.datePosted === 'pastWeek' ? 'Última semana' : q.datePosted === 'pastMonth' ? 'Último mês' : 'Qualquer'}
                                                                    </td>
                                                                    <td className="py-1.5 px-2 whitespace-nowrap font-mono text-[10px] text-emerald-400 font-bold">
                                                                        {q.resultsFound} card(s)
                                                                    </td>
                                                                    <td className="py-1.5 px-2.5 font-mono text-[9.5px] text-slate-400 truncate max-w-[280px]" title={q.searchUrl}>
                                                                        {q.queryParams || q.searchUrl}
                                                                    </td>
                                                                    <td className="py-1.5 px-2 text-right whitespace-nowrap">
                                                                        <a
                                                                            href={q.searchUrl}
                                                                            target="_blank"
                                                                            rel="noopener noreferrer"
                                                                            className="inline-flex items-center gap-1 px-2.5 py-1 rounded-lg bg-cyan-950 hover:bg-cyan-900 text-cyan-300 border border-cyan-700 text-[9.5px] font-bold shadow-sm transition-all"
                                                                            title="Abrir a URL exata no navegador"
                                                                        >
                                                                            <span>Abrir Busca</span>
                                                                            <i className="fas fa-external-link-alt text-[8px]"></i>
                                                                        </a>
                                                                    </td>
                                                                </tr>
                                                            ))}
                                                        </tbody>
                                                    </table>
                                                )
                                            ) : listFilter === 'diagnostics' ? (
                                                diagnostics.length === 0 ? (
                                                    <div className="text-center py-6 text-slate-500 text-xs">
                                                        Nenhum diagnóstico de formulário registrado até o momento.
                                                    </div>
                                                ) : (
                                                    <table className="w-full text-left border-collapse text-xs">
                                                        <thead className="sticky top-0 bg-[#080d0a]/95 backdrop-blur z-10">
                                                            <tr className="border-b border-slate-800/80 text-slate-400 font-semibold uppercase tracking-wider text-[9.5px]">
                                                                <th className="py-1.5 px-2 w-[70px]">Horário</th>
                                                                <th className="py-1.5 px-2.5 min-w-[200px]">Vaga & Empresa</th>
                                                                <th className="py-1.5 px-2 w-[65px]">Etapa</th>
                                                                <th className="py-1.5 px-2 min-w-[180px]">Obstáculo Identificado</th>
                                                                <th className="py-1.5 px-2 min-w-[220px]">Diagnóstico & Ações IA</th>
                                                                <th className="py-1.5 px-2 text-right w-[90px]">Status</th>
                                                            </tr>
                                                        </thead>
                                                        <tbody className="divide-y divide-slate-800/30">
                                                            {diagnostics.map((diag) => (
                                                                <tr key={diag.id} className="hover:bg-slate-800/25 transition-colors">
                                                                    <td className="py-1.5 px-2 whitespace-nowrap font-mono text-[10px] text-slate-400">
                                                                        {new Date(diag.createdAt).toLocaleTimeString('pt-BR')}
                                                                    </td>
                                                                    <td className="py-1.5 px-2.5">
                                                                        <div className="font-semibold text-slate-200 text-[11px] truncate max-w-[220px]" title={diag.jobTitle}>
                                                                            {diag.jobTitle}
                                                                        </div>
                                                                        <div className="text-[9.5px] text-emerald-400/80">{diag.company}</div>
                                                                    </td>
                                                                    <td className="py-1.5 px-2 whitespace-nowrap">
                                                                        <span className="px-1.5 py-0.5 rounded bg-slate-800 text-slate-300 text-[9px] font-mono">
                                                                            {diag.stepNumber === 0 ? 'Abertura' : `Etapa ${diag.stepNumber}`}
                                                                        </span>
                                                                    </td>
                                                                    <td className="py-1.5 px-2 text-[10px] text-amber-300/90 font-mono">
                                                                        {diag.issueDetected}
                                                                    </td>
                                                                    <td className="py-1.5 px-2 text-[10px] text-slate-300">
                                                                        <div className="truncate max-w-[260px]" title={diag.aiDiagnosis}>
                                                                            {diag.aiDiagnosis || '-'}
                                                                        </div>
                                                                    </td>
                                                                    <td className="py-1.5 px-2 text-right whitespace-nowrap">
                                                                        {diag.resolved ? (
                                                                            <span className="px-2 py-0.5 rounded bg-emerald-950 text-emerald-300 border border-emerald-800 text-[9px] font-bold">
                                                                                <i className="fas fa-check mr-1"></i>Resolvido
                                                                            </span>
                                                                        ) : (
                                                                            <span className="px-2 py-0.5 rounded bg-amber-950 text-amber-300 border border-amber-800 text-[9px] font-bold">
                                                                                <i className="fas fa-exclamation-triangle mr-1"></i>Pendente
                                                                            </span>
                                                                        )}
                                                                    </td>
                                                                </tr>
                                                            ))}
                                                        </tbody>
                                                    </table>
                                                )
                                            ) : listFilter === 'audit' ? (
                                                auditLogs.length === 0 ? (
                                                    <div className="text-center py-6 text-slate-500 text-xs">
                                                        Nenhum log de auditoria de filtros registrado até o momento. As vagas analisadas aparecerão aqui com o motivo exato de aceite ou rejeição.
                                                    </div>
                                                ) : (
                                                    <div>
                                                        <div className="flex items-center justify-between mb-2 pb-1.5 border-b border-slate-800/60">
                                                            <span className="text-[10px] text-slate-400">
                                                                Histórico de decisão de cada card analisado na tela do LinkedIn (Motivo de descarte / Aprovação).
                                                            </span>
                                                            <div className="flex items-center gap-2">
                                                                <a
                                                                    href="/api/audit-logs/export"
                                                                    target="_blank"
                                                                    rel="noopener noreferrer"
                                                                    className="inline-flex items-center gap-1.5 px-2.5 py-1 rounded bg-amber-950 hover:bg-amber-900 text-amber-300 border border-amber-700 text-[9.5px] font-bold shadow-sm transition-all"
                                                                    title="Baixar arquivo TXT completo de auditoria"
                                                                >
                                                                    <i className="fas fa-file-download text-[9px]"></i>
                                                                    <span>Baixar Log (.txt)</span>
                                                                </a>
                                                                <button
                                                                    onClick={handleClearAuditLogs}
                                                                    className="px-2 py-1 rounded bg-slate-900 hover:bg-rose-950 text-slate-400 hover:text-rose-300 border border-slate-800 hover:border-rose-800 text-[9.5px] transition-all"
                                                                    title="Limpar logs de auditoria"
                                                                >
                                                                    <i className="fas fa-trash-alt text-[9px]"></i>
                                                                </button>
                                                            </div>
                                                        </div>
                                                        <table className="w-full text-left border-collapse text-xs">
                                                            <thead className="sticky top-0 bg-[#080d0a]/95 backdrop-blur z-10">
                                                                <tr className="border-b border-slate-800/80 text-slate-400 font-semibold uppercase tracking-wider text-[9.5px]">
                                                                    <th className="py-1.5 px-2 w-[70px]">Horário</th>
                                                                    <th className="py-1.5 px-2 w-[90px]">Decisão</th>
                                                                    <th className="py-1.5 px-2.5 min-w-[210px]">Vaga & Empresa</th>
                                                                    <th className="py-1.5 px-2 min-w-[240px]">Motivo do Filtro / Diagnóstico</th>
                                                                    <th className="py-1.5 px-2 text-right w-[80px]">Vaga</th>
                                                                </tr>
                                                            </thead>
                                                            <tbody className="divide-y divide-slate-800/30">
                                                                {auditLogs.map((log) => (
                                                                    <tr key={log.id} className="hover:bg-slate-800/25 transition-colors">
                                                                        <td className="py-1.5 px-2 whitespace-nowrap font-mono text-[10px] text-slate-400">
                                                                            {new Date(log.createdAt).toLocaleTimeString('pt-BR')}
                                                                        </td>
                                                                        <td className="py-1.5 px-2 whitespace-nowrap">
                                                                            {log.decision === 'Aprovada' ? (
                                                                                <span className="px-1.5 py-0.5 rounded bg-emerald-950 text-emerald-300 border border-emerald-800 text-[9px] font-bold">
                                                                                    <i className="fas fa-check mr-1"></i>Aprovada
                                                                                </span>
                                                                            ) : log.decision === 'Já no Banco' ? (
                                                                                <span className="px-1.5 py-0.5 rounded bg-blue-950 text-blue-300 border border-blue-800 text-[9px] font-bold">
                                                                                    <i className="fas fa-database mr-1"></i>Já no Banco
                                                                                </span>
                                                                            ) : (
                                                                                <span className="px-1.5 py-0.5 rounded bg-rose-950 text-rose-300 border border-rose-800 text-[9px] font-bold">
                                                                                    <i className="fas fa-times mr-1"></i>Descartada
                                                                                </span>
                                                                            )}
                                                                        </td>
                                                                        <td className="py-1.5 px-2.5">
                                                                            <div className="font-semibold text-slate-200 text-[11px] truncate max-w-[220px]" title={log.jobTitle}>
                                                                                {log.jobTitle}
                                                                            </div>
                                                                            <div className="text-[9.5px] text-slate-400">
                                                                                <span className="text-emerald-400/80">{log.company}</span> • <span>{log.location || 'Brasil'}</span>
                                                                            </div>
                                                                        </td>
                                                                        <td className="py-1.5 px-2 text-[10px]">
                                                                            {log.decision === 'Aprovada' ? (
                                                                                <span className="text-emerald-400/90 font-medium">{log.matchDetails || 'Critérios atendidos'}</span>
                                                                            ) : (
                                                                                <span className="text-rose-300/90 font-medium">{log.rejectionReason}</span>
                                                                            )}
                                                                        </td>
                                                                        <td className="py-1.5 px-2 text-right whitespace-nowrap">
                                                                            {log.jobUrl ? (
                                                                                <a
                                                                                    href={log.jobUrl}
                                                                                    target="_blank"
                                                                                    rel="noopener noreferrer"
                                                                                    className="inline-flex items-center gap-1 px-2 py-0.5 rounded bg-slate-900 hover:bg-slate-800 text-slate-300 hover:text-white border border-slate-700 text-[9.5px] font-bold transition-all"
                                                                                    title="Abrir vaga no LinkedIn"
                                                                                >
                                                                                    <span>Abrir</span>
                                                                                    <i className="fas fa-external-link-alt text-[8px]"></i>
                                                                                </a>
                                                                            ) : (
                                                                                <span className="text-slate-600 text-[9px]">-</span>
                                                                            )}
                                                                        </td>
                                                                    </tr>
                                                                ))}
                                                            </tbody>
                                                        </table>
                                                    </div>
                                                )
                                            ) : listFilter === 'saved_searches' ? (
                                                <div className="space-y-3 p-1">
                                                    {/* Top bar de Links Salvos */}
                                                    <div className="flex flex-col sm:flex-row items-stretch sm:items-center justify-between gap-2.5 p-2.5 rounded-xl bg-indigo-950/25 border border-indigo-800/40">
                                                        <div className="flex items-center gap-2 flex-1">
                                                            <div className="relative flex-1 max-w-md">
                                                                <i className="fas fa-search absolute left-2.5 top-1/2 -translate-y-1/2 text-indigo-400 text-xs pointer-events-none"></i>
                                                                <input
                                                                    type="text"
                                                                    value={savedSearchFilterText}
                                                                    onChange={(e) => setSavedSearchFilterText(e.target.value)}
                                                                    placeholder="Filtrar por título, descrição ou palavras na URL..."
                                                                    className="w-full bg-slate-950 border border-indigo-700/60 focus:border-indigo-400 rounded-lg pl-8 pr-7 py-1 text-xs text-indigo-100 placeholder-slate-500 focus:outline-none"
                                                                />
                                                                {savedSearchFilterText && (
                                                                    <button
                                                                        type="button"
                                                                        onClick={() => setSavedSearchFilterText('')}
                                                                        className="absolute right-2 top-1/2 -translate-y-1/2 text-slate-400 hover:text-white text-xs"
                                                                    >
                                                                        ✕
                                                                    </button>
                                                                )}
                                                            </div>
                                                            <span className="text-[10.5px] font-mono text-indigo-300 font-bold px-2 py-1 rounded bg-black/50 border border-indigo-900/60 whitespace-nowrap">
                                                                {savedSearches.length} link(s) salvo(s)
                                                            </span>
                                                        </div>

                                                        <div className="flex items-center gap-2">
                                                            <button
                                                                type="button"
                                                                onClick={() => setShowNewSavedSearchModal(true)}
                                                                className="px-3 py-1.5 rounded-lg bg-indigo-600 hover:bg-indigo-500 text-white text-xs font-bold transition-all shadow-md flex items-center gap-1.5 active:scale-95 cursor-pointer"
                                                            >
                                                                <i className="fas fa-plus"></i>
                                                                <span>Salvar Novo Link</span>
                                                            </button>
                                                            <button
                                                                type="button"
                                                                onClick={fetchSavedSearches}
                                                                className="px-2.5 py-1.5 rounded-lg bg-black/40 hover:bg-slate-900 border border-indigo-800 text-indigo-300 text-xs font-semibold transition-all flex items-center gap-1 cursor-pointer"
                                                                title="Recarregar do banco"
                                                            >
                                                                <i className="fas fa-sync-alt text-[10px]"></i>
                                                            </button>
                                                        </div>
                                                    </div>

                                                    {/* Lista de links salvos */}
                                                    {(() => {
                                                        const filtered = savedSearches.filter(s => {
                                                            if (!savedSearchFilterText) return true;
                                                            const query = savedSearchFilterText.toLowerCase();
                                                            return (s.title && s.title.toLowerCase().includes(query)) ||
                                                                   (s.description && s.description.toLowerCase().includes(query)) ||
                                                                   (s.searchUrl && s.searchUrl.toLowerCase().includes(query));
                                                        });

                                                        if (savedSearches.length === 0) {
                                                            return (
                                                                <div className="text-center py-12 text-slate-400 text-xs space-y-2">
                                                                    <i className="fas fa-bookmark text-3xl text-indigo-400/50 block"></i>
                                                                    <div className="font-bold text-slate-200">Nenhum link salvo ainda</div>
                                                                    <div className="text-slate-500 max-w-md mx-auto">
                                                                        Salve URLs de buscas e sugestões do LinkedIn (ex: preferências, qualificações) para executar a automação diretamente nelas.
                                                                    </div>
                                                                    <button
                                                                        type="button"
                                                                        onClick={() => setShowNewSavedSearchModal(true)}
                                                                        className="mt-2 px-4 py-1.5 rounded-lg bg-indigo-600 hover:bg-indigo-500 text-white text-xs font-bold transition-all inline-flex items-center gap-1.5"
                                                                    >
                                                                        <i className="fas fa-plus"></i>
                                                                        <span>Cadastrar Primeiro Link</span>
                                                                    </button>
                                                                </div>
                                                            );
                                                        }

                                                        if (filtered.length === 0) {
                                                            return (
                                                                <div className="text-center py-8 text-slate-400 text-xs">
                                                                    Nenhum link encontrado para "{savedSearchFilterText}".
                                                                </div>
                                                            );
                                                        }

                                                        return (
                                                            <div className="grid grid-cols-1 gap-2.5">
                                                                {filtered.map(s => (
                                                                    <div
                                                                        key={s.id}
                                                                        className="p-3 rounded-xl bg-[#060a12]/90 border border-indigo-900/50 hover:border-indigo-700/80 transition-all flex flex-col md:flex-row md:items-center justify-between gap-3 shadow-sm hover:shadow-indigo-950/20"
                                                                    >
                                                                        <div className="space-y-1.5 flex-1 min-w-0">
                                                                            <div className="flex items-center gap-2 flex-wrap">
                                                                                <span className="px-2 py-0.5 rounded bg-indigo-950 text-indigo-300 border border-indigo-700 font-mono text-[10px] font-bold">
                                                                                    #{s.id}
                                                                                </span>
                                                                                <h4 className="font-bold text-slate-100 text-xs truncate max-w-lg">
                                                                                    {s.title}
                                                                                </h4>
                                                                                <span className="text-[9.5px] text-slate-500 flex items-center gap-1">
                                                                                    <i className="far fa-clock text-[8.5px]"></i>
                                                                                    {new Date(s.createdAt).toLocaleDateString('pt-BR')} {new Date(s.createdAt).toLocaleTimeString('pt-BR', { hour: '2-digit', minute: '2-digit' })}
                                                                                </span>
                                                                            </div>

                                                                            {s.description && (
                                                                                <p className="text-[11px] text-slate-300 leading-snug">
                                                                                    {s.description}
                                                                                </p>
                                                                            )}

                                                                            <div className="flex items-center gap-1 font-mono text-[9.5px] text-indigo-300/80 bg-black/40 px-2 py-1 rounded border border-indigo-950 truncate" title={s.searchUrl}>
                                                                                <i className="fas fa-link text-[8.5px] text-indigo-400 shrink-0"></i>
                                                                                <span className="truncate">{s.searchUrl}</span>
                                                                            </div>
                                                                        </div>

                                                                        <div className="flex items-center gap-1.5 shrink-0 self-end md:self-center flex-wrap">
                                                                            <button
                                                                                type="button"
                                                                                onClick={() => handleRunSavedSearch(s)}
                                                                                disabled={isRunning}
                                                                                className="px-3 py-1.5 rounded-lg bg-emerald-600 hover:bg-emerald-500 disabled:bg-slate-800 disabled:text-slate-600 text-slate-950 font-black text-[11px] transition-all shadow-md flex items-center gap-1.5 active:scale-95 cursor-pointer"
                                                                                title="Iniciar automação diretamente neste link do LinkedIn"
                                                                            >
                                                                                <i className="fas fa-play text-[9px]"></i>
                                                                                <span>Rodar Robô Aqui {pageNumber > 1 ? `(Pág. ${pageNumber})` : ''}</span>
                                                                            </button>

                                                                            <a
                                                                                href={s.searchUrl}
                                                                                target="_blank"
                                                                                rel="noopener noreferrer"
                                                                                className="px-2.5 py-1.5 rounded-lg bg-black/50 hover:bg-slate-900 border border-slate-700 text-slate-300 hover:text-white text-[10.5px] font-semibold transition-all flex items-center gap-1"
                                                                                title="Abrir no navegador em nova aba"
                                                                            >
                                                                                <i className="fas fa-external-link-alt text-[8.5px]"></i>
                                                                                <span>Abrir</span>
                                                                            </a>

                                                                            <button
                                                                                type="button"
                                                                                onClick={() => handleCopySavedSearchUrl(s.id, s.searchUrl)}
                                                                                className="px-2.5 py-1.5 rounded-lg bg-black/50 hover:bg-slate-900 border border-slate-700 text-slate-300 hover:text-white text-[10.5px] font-semibold transition-all flex items-center gap-1"
                                                                                title="Copiar URL completa"
                                                                            >
                                                                                <i className={`fas fa-${copiedSavedSearchId === s.id ? 'check text-emerald-400' : 'copy'} text-[8.5px]`}></i>
                                                                                <span>{copiedSavedSearchId === s.id ? 'Copiado!' : 'Copiar'}</span>
                                                                            </button>

                                                                            <button
                                                                                type="button"
                                                                                onClick={() => handleDeleteSavedSearch(s.id, s.title)}
                                                                                className="p-1.5 rounded-lg bg-rose-950/40 hover:bg-rose-900 border border-rose-800/60 text-rose-300 hover:text-rose-100 text-[10.5px] transition-all cursor-pointer"
                                                                                title="Excluir link salvo"
                                                                            >
                                                                                <i className="fas fa-trash-alt"></i>
                                                                            </button>
                                                                        </div>
                                                                    </div>
                                                                ))}
                                                            </div>
                                                        );
                                                    })()}
                                                </div>
                                            ) : filteredApplications.length === 0 ? (
                                                <div className="text-center py-6 text-slate-500 text-xs">
                                                    Nenhuma vaga encontrada com o filtro selecionado.
                                                </div>
                                            ) : (
                                                <table className="w-full text-left border-collapse text-xs">
                                                    <thead className="sticky top-0 bg-[#080d0a] z-20 shadow-md">
                                                        <tr className="border-b border-slate-800/80 text-slate-400 font-semibold uppercase tracking-wider text-[9.5px]">
                                                            {/* 0. SELEÇÃO EM MASSA */}
                                                            <th className="py-1.5 px-2 w-[38px] text-center">
                                                                <input
                                                                    type="checkbox"
                                                                    checked={filteredApplications.length > 0 && filteredApplications.every(a => batchSelectedIds.includes(a.id))}
                                                                    onChange={(e) => {
                                                                        if (e.target.checked) {
                                                                            const allVisibleIds = filteredApplications.map(a => a.id);
                                                                            setBatchSelectedIds(prev => Array.from(new Set([...prev, ...allVisibleIds])));
                                                                        } else {
                                                                            const visibleSet = new Set(filteredApplications.map(a => a.id));
                                                                            setBatchSelectedIds(prev => prev.filter(id => !visibleSet.has(id)));
                                                                        }
                                                                    }}
                                                                    className="w-3.5 h-3.5 rounded border-slate-700 bg-slate-900 text-cyan-400 focus:ring-cyan-400 focus:ring-offset-0 cursor-pointer accent-cyan-500 transition-all"
                                                                    title="Selecionar / Desmarcar todas as vagas visíveis no filtro"
                                                                />
                                                            </th>

                                                            {/* 1. TIPO */}
                                                            <th className="py-1.5 px-2 w-[85px] relative">
                                                                <div className="flex items-center justify-between gap-1">
                                                                    <span
                                                                        onClick={() => handleSort('tipo')}
                                                                        className="cursor-pointer hover:text-emerald-300 flex items-center gap-1 select-none flex-1 truncate"
                                                                        title="Clique para ordenar por Tipo"
                                                                    >
                                                                        Tipo
                                                                        {sortColumn === 'tipo' ? (
                                                                            sortDirection === 'asc' ? <i className="fas fa-sort-up text-emerald-400 font-bold"></i> : <i className="fas fa-sort-down text-emerald-400 font-bold"></i>
                                                                        ) : <i className="fas fa-sort text-slate-600 opacity-30 hover:opacity-100 text-[8px]"></i>}
                                                                    </span>
                                                                    <button
                                                                        type="button"
                                                                        onClick={(e) => toggleFilterMenu('tipo', e)}
                                                                        className={`excel-filter-btn p-1 rounded text-[8.5px] transition-all cursor-pointer ${isFilterActive('tipo') ? 'bg-amber-950 text-amber-400 border border-amber-600 font-bold shadow-sm' : 'text-slate-500 hover:text-slate-300 hover:bg-slate-800'}`}
                                                                        title="Filtrar Tipo (Estilo Excel)"
                                                                    >
                                                                        <i className="fas fa-filter"></i>
                                                                    </button>
                                                                </div>
                                                                {activeFilterMenu === 'tipo' && renderFilterPopover('tipo', 'Tipo', false)}
                                                            </th>

                                                            {/* 2. CREATEDAT */}
                                                            <th className="py-1.5 px-2 w-[115px] relative">
                                                                <div className="flex items-center justify-between gap-1">
                                                                    <span
                                                                        onClick={() => handleSort('createdAt')}
                                                                        className="cursor-pointer hover:text-emerald-300 flex items-center gap-1 select-none flex-1 truncate"
                                                                        title="Clique para ordenar por Data de Criação"
                                                                    >
                                                                        CreatedAt
                                                                        {sortColumn === 'createdAt' ? (
                                                                            sortDirection === 'asc' ? <i className="fas fa-sort-up text-emerald-400 font-bold"></i> : <i className="fas fa-sort-down text-emerald-400 font-bold"></i>
                                                                        ) : <i className="fas fa-sort text-slate-600 opacity-30 hover:opacity-100 text-[8px]"></i>}
                                                                    </span>
                                                                    <button
                                                                        type="button"
                                                                        onClick={(e) => toggleFilterMenu('createdAt', e)}
                                                                        className={`excel-filter-btn p-1 rounded text-[8.5px] transition-all cursor-pointer ${isFilterActive('createdAt') ? 'bg-amber-950 text-amber-400 border border-amber-600 font-bold shadow-sm' : 'text-slate-500 hover:text-slate-300 hover:bg-slate-800'}`}
                                                                        title="Filtrar Data de Criação (Estilo Excel)"
                                                                    >
                                                                        <i className="fas fa-filter"></i>
                                                                    </button>
                                                                </div>
                                                                {activeFilterMenu === 'createdAt' && renderFilterPopover('createdAt', 'Data de Criação', false)}
                                                            </th>

                                                            {/* 3. APPLIEDAT */}
                                                            <th className="py-1.5 px-2 w-[115px] relative">
                                                                <div className="flex items-center justify-between gap-1">
                                                                    <span
                                                                        onClick={() => handleSort('appliedAt')}
                                                                        className="cursor-pointer hover:text-emerald-300 flex items-center gap-1 select-none flex-1 truncate"
                                                                        title="Clique para ordenar por Data de Envio"
                                                                    >
                                                                        AppliedAt
                                                                        {sortColumn === 'appliedAt' ? (
                                                                            sortDirection === 'asc' ? <i className="fas fa-sort-up text-emerald-400 font-bold"></i> : <i className="fas fa-sort-down text-emerald-400 font-bold"></i>
                                                                        ) : <i className="fas fa-sort text-slate-600 opacity-30 hover:opacity-100 text-[8px]"></i>}
                                                                    </span>
                                                                    <button
                                                                        type="button"
                                                                        onClick={(e) => toggleFilterMenu('appliedAt', e)}
                                                                        className={`excel-filter-btn p-1 rounded text-[8.5px] transition-all cursor-pointer ${isFilterActive('appliedAt') ? 'bg-amber-950 text-amber-400 border border-amber-600 font-bold shadow-sm' : 'text-slate-500 hover:text-slate-300 hover:bg-slate-800'}`}
                                                                        title="Filtrar Status de Envio (Estilo Excel)"
                                                                    >
                                                                        <i className="fas fa-filter"></i>
                                                                    </button>
                                                                </div>
                                                                {activeFilterMenu === 'appliedAt' && renderFilterPopover('appliedAt', 'Status de Envio', false)}
                                                            </th>

                                                            {/* 4. PLAT */}
                                                            <th className="py-1.5 px-2 w-[85px] relative">
                                                                <div className="flex items-center justify-between gap-1">
                                                                    <span
                                                                        onClick={() => handleSort('platform')}
                                                                        className="cursor-pointer hover:text-emerald-300 flex items-center gap-1 select-none flex-1 truncate"
                                                                        title="Clique para ordenar por Plataforma"
                                                                    >
                                                                        Plat
                                                                        {sortColumn === 'platform' ? (
                                                                            sortDirection === 'asc' ? <i className="fas fa-sort-up text-emerald-400 font-bold"></i> : <i className="fas fa-sort-down text-emerald-400 font-bold"></i>
                                                                        ) : <i className="fas fa-sort text-slate-600 opacity-30 hover:opacity-100 text-[8px]"></i>}
                                                                    </span>
                                                                    <button
                                                                        type="button"
                                                                        onClick={(e) => toggleFilterMenu('platform', e)}
                                                                        className={`excel-filter-btn p-1 rounded text-[8.5px] transition-all cursor-pointer ${isFilterActive('platform') ? 'bg-amber-950 text-amber-400 border border-amber-600 font-bold shadow-sm' : 'text-slate-500 hover:text-slate-300 hover:bg-slate-800'}`}
                                                                        title="Filtrar Plataforma (Estilo Excel)"
                                                                    >
                                                                        <i className="fas fa-filter"></i>
                                                                    </button>
                                                                </div>
                                                                {activeFilterMenu === 'platform' && renderFilterPopover('platform', 'Plataforma', false)}
                                                            </th>

                                                            {/* 5. STATUS */}
                                                            <th className="py-1.5 px-2 w-[110px] relative">
                                                                <div className="flex items-center justify-between gap-1">
                                                                    <span
                                                                        onClick={() => handleSort('status')}
                                                                        className="cursor-pointer hover:text-emerald-300 flex items-center gap-1 select-none flex-1 truncate"
                                                                        title="Clique para ordenar por Status"
                                                                    >
                                                                        Status
                                                                        {sortColumn === 'status' ? (
                                                                            sortDirection === 'asc' ? <i className="fas fa-sort-up text-emerald-400 font-bold"></i> : <i className="fas fa-sort-down text-emerald-400 font-bold"></i>
                                                                        ) : <i className="fas fa-sort text-slate-600 opacity-30 hover:opacity-100 text-[8px]"></i>}
                                                                    </span>
                                                                    <button
                                                                        type="button"
                                                                        onClick={(e) => toggleFilterMenu('status', e)}
                                                                        className={`excel-filter-btn p-1 rounded text-[8.5px] transition-all cursor-pointer ${isFilterActive('status') ? 'bg-amber-950 text-amber-400 border border-amber-600 font-bold shadow-sm' : 'text-slate-500 hover:text-slate-300 hover:bg-slate-800'}`}
                                                                        title="Filtrar Status (Estilo Excel)"
                                                                    >
                                                                        <i className="fas fa-filter"></i>
                                                                    </button>
                                                                </div>
                                                                {activeFilterMenu === 'status' && renderFilterPopover('status', 'Status', false)}
                                                            </th>

                                                            {/* 6. TÍTULO DA VAGA & EMPRESA */}
                                                            <th className="py-1.5 px-2.5 min-w-[260px] relative">
                                                                <div className="flex items-center justify-between gap-1">
                                                                    <span
                                                                        onClick={() => handleSort('titleCompany')}
                                                                        className="cursor-pointer hover:text-emerald-300 flex items-center gap-1 select-none flex-1 truncate"
                                                                        title="Clique para ordenar por Vaga e Empresa"
                                                                    >
                                                                        Título da Vaga & Empresa
                                                                        {sortColumn === 'titleCompany' ? (
                                                                            sortDirection === 'asc' ? <i className="fas fa-sort-up text-emerald-400 font-bold"></i> : <i className="fas fa-sort-down text-emerald-400 font-bold"></i>
                                                                        ) : <i className="fas fa-sort text-slate-600 opacity-30 hover:opacity-100 text-[8px]"></i>}
                                                                    </span>
                                                                    <button
                                                                        type="button"
                                                                        onClick={(e) => toggleFilterMenu('titleCompany', e)}
                                                                        className={`excel-filter-btn p-1 rounded text-[8.5px] transition-all cursor-pointer ${isFilterActive('titleCompany') ? 'bg-amber-950 text-amber-400 border border-amber-600 font-bold shadow-sm' : 'text-slate-500 hover:text-slate-300 hover:bg-slate-800'}`}
                                                                        title="Pesquisar Título ou Empresa (Estilo Excel)"
                                                                    >
                                                                        <i className="fas fa-search"></i>
                                                                    </button>
                                                                </div>
                                                                {activeFilterMenu === 'titleCompany' && renderFilterPopover('titleCompany', 'Título & Empresa', false)}
                                                            </th>

                                                            {/* 7. STACK */}
                                                            <th className="py-1.5 px-2 w-[115px] relative">
                                                                <div className="flex items-center justify-between gap-1">
                                                                    <span
                                                                        onClick={() => handleSort('detectedStack')}
                                                                        className="cursor-pointer hover:text-emerald-300 flex items-center gap-1 select-none flex-1 truncate"
                                                                        title="Clique para ordenar por Stack Técnica"
                                                                    >
                                                                        Stack
                                                                        {sortColumn === 'detectedStack' ? (
                                                                            sortDirection === 'asc' ? <i className="fas fa-sort-up text-emerald-400 font-bold"></i> : <i className="fas fa-sort-down text-emerald-400 font-bold"></i>
                                                                        ) : <i className="fas fa-sort text-slate-600 opacity-30 hover:opacity-100 text-[8px]"></i>}
                                                                    </span>
                                                                    <button
                                                                        type="button"
                                                                        onClick={(e) => toggleFilterMenu('detectedStack', e)}
                                                                        className={`excel-filter-btn p-1 rounded text-[8.5px] transition-all cursor-pointer ${isFilterActive('detectedStack') ? 'bg-amber-950 text-amber-400 border border-amber-600 font-bold shadow-sm' : 'text-slate-500 hover:text-slate-300 hover:bg-slate-800'}`}
                                                                        title="Filtrar Stack (Estilo Excel)"
                                                                    >
                                                                        <i className="fas fa-filter"></i>
                                                                    </button>
                                                                </div>
                                                                {activeFilterMenu === 'detectedStack' && renderFilterPopover('detectedStack', 'Stack Técnica', true)}
                                                            </th>

                                                            {/* 8. CURRÍCULO */}
                                                            <th className="py-1.5 px-2 min-w-[130px] relative">
                                                                <div className="flex items-center justify-between gap-1">
                                                                    <span
                                                                        onClick={() => handleSort('resumeUsed')}
                                                                        className="cursor-pointer hover:text-emerald-300 flex items-center gap-1 select-none flex-1 truncate"
                                                                        title="Clique para ordenar por Currículo"
                                                                    >
                                                                        Currículo
                                                                        {sortColumn === 'resumeUsed' ? (
                                                                            sortDirection === 'asc' ? <i className="fas fa-sort-up text-emerald-400 font-bold"></i> : <i className="fas fa-sort-down text-emerald-400 font-bold"></i>
                                                                        ) : <i className="fas fa-sort text-slate-600 opacity-30 hover:opacity-100 text-[8px]"></i>}
                                                                    </span>
                                                                    <button
                                                                        type="button"
                                                                        onClick={(e) => toggleFilterMenu('resumeUsed', e)}
                                                                        className={`excel-filter-btn p-1 rounded text-[8.5px] transition-all cursor-pointer ${isFilterActive('resumeUsed') ? 'bg-amber-950 text-amber-400 border border-amber-600 font-bold shadow-sm' : 'text-slate-500 hover:text-slate-300 hover:bg-slate-800'}`}
                                                                        title="Filtrar Currículo/Idioma (Estilo Excel)"
                                                                    >
                                                                        <i className="fas fa-filter"></i>
                                                                    </button>
                                                                </div>
                                                                {activeFilterMenu === 'resumeUsed' && renderFilterPopover('resumeUsed', 'Currículo', true)}
                                                            </th>

                                                            {/* 9. AÇÃO */}
                                                            <th className="py-1.5 px-2 text-right w-[75px]">Ação</th>
                                                        </tr>
                                                    </thead>
                                                    <tbody className="divide-y divide-slate-800/30">
                                                        {filteredApplications.map((app) => {
                                                            const isSelected = selectedJobId === app.id;
                                                            const isBatchSelected = batchSelectedIds.includes(app.id);
                                                            return (
                                                                <tr
                                                                    key={app.id}
                                                                    onClick={() => setSelectedJobId(isSelected ? null : app.id)}
                                                                    title={isSelected ? "Vaga em destaque (Clique para desmarcar)" : "Clique nesta linha para dar destaque ou marque o checkbox para ações em lote"}
                                                                    className={`cursor-pointer transition-all duration-150 select-none ${isSelected
                                                                            ? 'bg-emerald-950/85 border-l-[6px] border-l-emerald-400 ring-1 ring-emerald-500/70 row-selected-highlight text-white'
                                                                            : isBatchSelected
                                                                                ? 'bg-cyan-950/45 border-l-[6px] border-l-cyan-400 ring-1 ring-cyan-500/40 text-cyan-100'
                                                                                : 'hover:bg-slate-800/35 border-l-[6px] border-l-transparent'
                                                                        }`}
                                                                >
                                                                    {/* Checkbox de Seleção Individual */}
                                                                    <td className="py-1.5 px-2 text-center whitespace-nowrap" onClick={(e) => e.stopPropagation()}>
                                                                        <input
                                                                            type="checkbox"
                                                                            checked={isBatchSelected}
                                                                            onChange={(e) => {
                                                                                if (e.target.checked) {
                                                                                    setBatchSelectedIds(prev => [...prev, app.id]);
                                                                                } else {
                                                                                    setBatchSelectedIds(prev => prev.filter(id => id !== app.id));
                                                                                }
                                                                            }}
                                                                            className="w-3.5 h-3.5 rounded border-slate-700 bg-slate-900 text-cyan-400 focus:ring-cyan-400 focus:ring-offset-0 cursor-pointer accent-cyan-500 transition-all"
                                                                            title={`Marcar vaga #${app.id} para ação em lote`}
                                                                        />
                                                                    </td>
                                                                    <td className="py-1.5 px-2 whitespace-nowrap">
                                                                        <div className="flex items-center gap-1.5">
                                                                            {isSelected && (
                                                                                <i className="fas fa-chevron-right text-emerald-400 text-[10px] animate-pulse" title="Linha Selecionada"></i>
                                                                            )}
                                                                            {getOriginBadge(app.isSimulation)}
                                                                        </div>
                                                                    </td>
                                                                    <td className="py-1.5 px-2 whitespace-nowrap font-mono text-[10px] text-slate-300">
                                                                        <div className="flex items-center gap-1.5" title={`Data de Captura/Criação: ${app.createdAt ? new Date(app.createdAt).toLocaleString('pt-BR') : '-'}`}>
                                                                            <i className="far fa-calendar-plus text-slate-500 text-[9px]"></i>
                                                                            <span className={isSelected ? 'text-white font-semibold' : ''}>{formatDate(app.createdAt)}</span>
                                                                        </div>
                                                                    </td>
                                                                    <td className="py-1.5 px-2 whitespace-nowrap font-mono text-[10px]">
                                                                        {app.appliedAt ? (
                                                                            <div className="flex items-center gap-1.5 text-emerald-300 font-semibold" title={`Data da Candidatura: ${new Date(app.appliedAt).toLocaleString('pt-BR')}`}>
                                                                                <i className="fas fa-check-circle text-emerald-400 text-[9px]"></i>
                                                                                <span>{formatDate(app.appliedAt)}</span>
                                                                            </div>
                                                                        ) : (
                                                                            <div className="flex items-center gap-1 text-slate-500 italic text-[9.5px]" title="Ainda não submetida">
                                                                                <i className="far fa-clock text-[8.5px] text-slate-600"></i>
                                                                                <span>Pendente</span>
                                                                            </div>
                                                                        )}
                                                                    </td>
                                                                    <td className="py-1.5 px-2 whitespace-nowrap">
                                                                        {getPlatformBadge(app.platform)}
                                                                    </td>
                                                                    <td className="py-1.5 px-2 whitespace-nowrap">
                                                                        {getStatusBadge(app.status)}
                                                                    </td>
                                                                    <td className="py-1.5 px-2.5">
                                                                        <div className="flex items-center gap-1.5 flex-wrap">
                                                                            <span className={`px-1.5 py-0.2 rounded font-mono text-[9.5px] font-bold shrink-0 transition-all ${isSelected
                                                                                    ? 'bg-emerald-400 text-slate-950 ring-2 ring-emerald-300 font-black shadow-md flex items-center gap-1'
                                                                                    : 'bg-slate-800 text-emerald-400 border border-slate-700/80'
                                                                                }`} title={`ID do Banco SQL: ${app.id}`}>
                                                                                #{app.id}
                                                                                {isSelected && <i className="fas fa-bullseye text-[8.5px]"></i>}
                                                                            </span>
                                                                            <div className={`text-[11.5px] leading-tight transition-colors flex items-center gap-1.5 flex-wrap ${isSelected ? 'font-black text-emerald-200' : 'font-bold text-slate-100'
                                                                                }`}>
                                                                                <span>{app.jobTitle}</span>
                                                                                {isSelected && (
                                                                                    <span className="px-1.5 py-0.2 rounded bg-emerald-500/30 text-emerald-300 border border-emerald-500/60 font-mono text-[8.5px] font-bold shadow-sm">
                                                                                        🎯 EM DESTAQUE
                                                                                    </span>
                                                                                )}
                                                                            </div>
                                                                        </div>
                                                                        <div className={`text-[9.5px] mt-0.5 flex items-center gap-1.5 flex-wrap ${isSelected ? 'text-slate-200' : 'text-slate-400'
                                                                            }`}>
                                                                            <span className={`font-semibold ${isSelected ? 'text-emerald-300 font-bold' : 'text-emerald-400/80'}`}>{app.company}</span> • <span>{app.location}</span>
                                                                            {app.notes && (
                                                                                <span className={`text-[9px] font-mono truncate max-w-[280px] ${isSelected ? 'text-slate-300' : 'text-slate-500'}`} title={app.notes}>
                                                                                    • {app.notes.substring(0, 75)}...
                                                                                </span>
                                                                            )}
                                                                        </div>
                                                                    </td>
                                                                    <td className="py-1.5 px-2 whitespace-nowrap">
                                                                        {getStackBadge(app.detectedStack)}
                                                                    </td>
                                                                    <td className="py-1.5 px-2">
                                                                        <div className="flex items-center gap-1.5">
                                                                            <span className={`px-1.5 py-0.2 rounded text-[8.5px] font-bold font-mono shrink-0 ${(app.resumeUsed && app.resumeUsed.includes('_EN')) ? 'bg-cyan-950 text-cyan-300 border border-cyan-800' : 'bg-emerald-950 text-emerald-300 border border-emerald-800'
                                                                                }`}>
                                                                                {(app.resumeUsed && app.resumeUsed.includes('_EN')) ? 'EN' : 'PT'}
                                                                            </span>
                                                                            <div className={`text-[10px] font-mono truncate max-w-[140px] ${isSelected ? 'text-white font-semibold' : 'text-slate-300'}`} title={app.resumeUsed}>
                                                                                {app.resumeUsed}
                                                                            </div>
                                                                        </div>
                                                                    </td>
                                                                    <td className="py-1.5 px-2 text-right whitespace-nowrap">
                                                                        <div className="flex items-center justify-end gap-1.5">
                                                                            {(app.status === 'Requer Revisão' || app.status === 'Capturada') && (
                                                                                <button
                                                                                    onClick={(e) => { e.stopPropagation(); setSelectedJobId(app.id); handleRetryApplication(app.id, app.jobTitle); }}
                                                                                    disabled={isRunning || retryingJobId === app.id}
                                                                                    className={`inline-flex items-center gap-1 px-2 py-0.5 rounded text-[9.5px] font-bold shadow-sm transition-all disabled:opacity-40 disabled:cursor-not-allowed hover:scale-105 active:scale-95 ${
                                                                                        app.status === 'Capturada'
                                                                                            ? 'bg-blue-950/90 hover:bg-blue-900 text-blue-300 border border-blue-500/80 shadow-[0_0_8px_rgba(59,130,246,0.25)]'
                                                                                            : 'bg-indigo-950/90 hover:bg-indigo-900 text-indigo-300 border border-indigo-500/80'
                                                                                    }`}
                                                                                    title={app.status === 'Capturada' ? "Disparar candidatura automática no Chromium para esta vaga capturada" : "Tentar enviar candidatura novamente de forma assistida no Chromium"}
                                                                                >
                                                                                    {retryingJobId === app.id ? (
                                                                                        <>
                                                                                            <i className="fas fa-spinner fa-spin text-[8px]"></i>
                                                                                            <span>{app.status === 'Capturada' ? 'Candidatando...' : 'Insistindo...'}</span>
                                                                                        </>
                                                                                    ) : (
                                                                                        <>
                                                                                            <i className={`fas ${app.status === 'Capturada' ? 'fa-bolt' : 'fa-redo-alt'} text-[8px]`}></i>
                                                                                            <span>Insistir</span>
                                                                                        </>
                                                                                    )}
                                                                                </button>
                                                                            )}
                                                                            {app.status === 'Requer Revisão' ? (
                                                                                <a
                                                                                    href={app.jobUrl}
                                                                                    target="_blank"
                                                                                    rel="noopener noreferrer"
                                                                                    onClick={() => setSelectedJobId(app.id)}
                                                                                    className="inline-flex items-center gap-1 px-2.5 py-0.5 rounded bg-amber-950 hover:bg-amber-900 text-amber-300 border border-amber-500 text-[9.5px] font-bold shadow-sm transition-all"
                                                                                    title="Abrir no LinkedIn para concluir candidatura manualmente"
                                                                                >
                                                                                    <span>Revisar</span>
                                                                                    <i className="fas fa-external-link-alt text-[8px]"></i>
                                                                                </a>
                                                                            ) : (app.status === 'Trancada' || app.status === 'Encerrada') ? (
                                                                                <a
                                                                                    href={app.jobUrl}
                                                                                    target="_blank"
                                                                                    rel="noopener noreferrer"
                                                                                    onClick={() => setSelectedJobId(app.id)}
                                                                                    className="inline-flex items-center gap-1 px-2 py-0.5 rounded bg-zinc-900 hover:bg-zinc-800 text-rose-300 border border-rose-900/60 text-[9.5px] font-medium transition-all"
                                                                                    title="Vaga encerrada pelo recrutador no LinkedIn (Não aceita mais candidaturas)"
                                                                                >
                                                                                    <i className="fas fa-lock text-[8px]"></i>
                                                                                    <span>Trancada</span>
                                                                                    <i className="fas fa-external-link-alt text-[8px] opacity-60"></i>
                                                                                </a>
                                                                            ) : (
                                                                                <a
                                                                                    href={app.jobUrl}
                                                                                    target="_blank"
                                                                                    rel="noopener noreferrer"
                                                                                    onClick={() => setSelectedJobId(app.id)}
                                                                                    className="inline-flex items-center gap-1 px-2 py-0.5 rounded bg-emerald-950/80 hover:bg-emerald-900 text-emerald-300 border border-emerald-800/70 text-[9.5px] font-medium transition-all"
                                                                                    title="Abrir anúncio da vaga"
                                                                                >
                                                                                    <span>Abrir</span>
                                                                                    <i className="fas fa-external-link-alt text-[8px]"></i>
                                                                                </a>
                                                                            )}
                                                                        </div>
                                                                    </td>
                                                                </tr>
                                                            );
                                                        })}
                                                    </tbody>
                                                </table>
                                            )}
                                        </div>
                                    </div>

                                    {/* Live Terminal Console (Sincronizado na altura compacta) */}
                                    <div className={`xl:col-span-4 2xl:col-span-4 border rounded-xl p-3 shadow-md flex flex-col ${t.cardBg}`}>
                                        {logs.some(l => l.includes('AGUARDANDO C') || l.includes('CÓDIGO') || l.includes('C?DIGO')) && (
                                            <div className="bg-amber-950/90 border-2 border-amber-400 rounded-xl p-3 mb-2 shadow-lg shadow-amber-500/30 flex flex-col gap-2 animate-pulse">
                                                <div className="flex items-center gap-2">
                                                    <span className="text-xl">📬</span>
                                                    <div>
                                                        <div className="text-amber-300 font-bold text-xs">CÓDIGO ENVIADO AO SEU GMAIL!</div>
                                                        <div className="text-amber-200/80 text-[10px]">O Indeed enviou 6 números para <b>seu e-mail cadastrado</b>. Digite abaixo:</div>
                                                    </div>
                                                </div>
                                                <div className="flex items-center gap-2">
                                                    <input
                                                        type="text"
                                                        maxLength="6"
                                                        placeholder="Ex: 123456"
                                                        value={verifyCode}
                                                        onChange={e => setVerifyCode(e.target.value.replace(/\D/g, ''))}
                                                        className="bg-slate-950 border border-amber-400 text-amber-300 font-mono text-center font-bold px-3 py-1.5 rounded-lg text-sm w-full focus:outline-none focus:ring-1 focus:ring-amber-400"
                                                    />
                                                    <button
                                                        onClick={handleSendCode}
                                                        disabled={codeSending || verifyCode.length < 4}
                                                        className="bg-amber-400 hover:bg-amber-300 text-slate-950 font-black px-4 py-1.5 rounded-lg text-xs transition-all whitespace-nowrap active:scale-95 disabled:opacity-50 shadow-md shadow-amber-400/30"
                                                    >
                                                        {codeSending ? 'Enviando...' : 'Confirmar 🚀'}
                                                    </button>
                                                </div>
                                            </div>
                                        )}
                                        <div className="flex items-center justify-between mb-2 border-b border-slate-800/80 pb-2">
                                            <div className="flex items-center gap-2">
                                                <div className="flex gap-1.5">
                                                    <span className="w-2 h-2 rounded-full bg-rose-500"></span>
                                                    <span className="w-2 h-2 rounded-full bg-amber-500"></span>
                                                    <span className="w-2 h-2 rounded-full bg-emerald-500"></span>
                                                </div>
                                                <span className="text-xs font-mono text-slate-400 ml-1">daemon.log</span>
                                            </div>
                                            <div className="flex items-center gap-1.5">
                                                <a
                                                    href="/api/logs/raw"
                                                    target="_blank"
                                                    rel="noopener noreferrer"
                                                    className="inline-flex items-center gap-1 px-2 py-0.5 rounded bg-slate-900 hover:bg-slate-800 text-amber-300 hover:text-amber-200 border border-amber-800/70 text-[9.5px] font-mono font-bold transition-all shadow-sm"
                                                    title="Abrir arquivo de log físico completo em nova aba (estilo IIS/servidor)"
                                                >
                                                    <i className="fas fa-file-alt text-amber-400 text-[8.5px]"></i>
                                                    <span>Abrir .log</span>
                                                    <i className="fas fa-external-link-alt text-[7.5px] text-slate-400"></i>
                                                </a>
                                                <a
                                                    href="/api/logs/download"
                                                    target="_blank"
                                                    rel="noopener noreferrer"
                                                    className="inline-flex items-center gap-1 px-1.5 py-0.5 rounded bg-slate-900 hover:bg-slate-800 text-slate-300 hover:text-white border border-slate-700 text-[9.5px] font-mono transition-all shadow-sm"
                                                    title="Baixar arquivo de log (.log) em disco"
                                                >
                                                    <i className="fas fa-download text-[8.5px]"></i>
                                                </a>
                                                <span className="text-[9px] font-mono bg-black/40 text-emerald-400 px-1.5 py-0.5 rounded border border-emerald-950">
                                                    STREAM
                                                </span>
                                            </div>
                                        </div>

                                        <div
                                            ref={terminalContainerRef}
                                            className="flex-1 bg-black/80 rounded-lg p-2.5 font-mono text-[10px] overflow-y-auto max-h-[220px] custom-scroll space-y-0.5 border border-slate-950"
                                        >
                                            {logs.length === 0 ? (
                                                <div className="text-slate-500 italic py-4 text-center">Nenhum log gravado ainda...</div>
                                            ) : (
                                                logs.map((log, index) => {
                                                    const isError = log.includes("[ERRO") || log.includes("🛑");
                                                    const isStack = log.includes("[STACK");
                                                    const isCv = log.includes("[CV") || log.includes("[CURRÍCULO");
                                                    const isDb = log.includes("[SQL SERVER");

                                                    let colorClass = "text-slate-400";
                                                    if (isError) colorClass = "text-rose-400 font-bold";
                                                    else if (isStack) colorClass = "text-cyan-400 font-semibold";
                                                    else if (isCv) colorClass = "text-emerald-300 font-semibold";
                                                    else if (isDb) colorClass = "text-emerald-400 font-semibold";

                                                    return (
                                                        <div key={index} className={`leading-tight break-words ${colorClass}`}>
                                                            {log}
                                                        </div>
                                                    );
                                                })
                                            )}
                                        </div>
                                    </div>
                                </div>

                                {/* Resume Repository */}
                                <div className={`border rounded-xl p-3.5 ${t.cardBg}`}>
                                    <div className="flex items-center justify-between mb-2.5">
                                        <div className="flex items-center gap-2">
                                            <i className="fas fa-folder-open text-emerald-400 text-xs"></i>
                                            <h3 className="font-bold text-xs uppercase tracking-wider">
                                                Repositório Local de Currículos (D:\Downloads\meu_cv\ia_cv)
                                            </h3>
                                        </div>
                                        <span className="text-[10px] text-slate-400 font-mono">
                                            {resumes.length} modelos disponíveis (PT-BR & Internacional EN)
                                        </span>
                                    </div>
                                    <div className="grid grid-cols-1 md:grid-cols-2 lg:grid-cols-3 gap-2.5">
                                        {resumes.map((cv, idx) => {
                                            const isEn = cv.name.includes('_EN');
                                            return (
                                                <div key={idx} className="bg-black/40 border border-slate-800/80 p-2.5 rounded-lg flex items-center gap-2.5 hover:border-slate-700 transition-colors">
                                                    <div className={`w-7 h-7 rounded-lg border flex items-center justify-center text-xs ${isEn ? 'bg-cyan-950/80 border-cyan-700 text-cyan-400' : 'bg-emerald-950/80 border-emerald-700 text-emerald-400'
                                                        }`}>
                                                        <i className="fas fa-file-word"></i>
                                                    </div>
                                                    <div className="overflow-hidden flex-1">
                                                        <div className="flex items-center justify-between gap-1">
                                                            <div className="text-[11px] font-semibold text-slate-200 truncate" title={cv.name}>
                                                                {cv.name}
                                                            </div>
                                                            <span className={`px-1.5 py-0.2 rounded text-[8.5px] font-bold font-mono shrink-0 ${isEn ? 'bg-cyan-950 text-cyan-300 border border-cyan-800' : 'bg-emerald-950 text-emerald-300 border border-emerald-800'
                                                                }`}>
                                                                {isEn ? 'EN' : 'PT'}
                                                            </span>
                                                        </div>
                                                        <div className="text-[9.5px] text-slate-500 font-mono mt-0.5">
                                                            {(cv.sizeBytes / 1024).toFixed(1)} KB • {isEn ? 'Internacional (Inglês)' : 'Nacional (Português)'}
                                                        </div>
                                                    </div>
                                                </div>
                                            );
                                        })}
                                    </div>
                                </div>
                            </>
                        )}

                        {/* ======================================================== */}
                        {/* PAINEL ANALÍTICO & DASHBOARD EXECUTIVO */}
                        {/* ======================================================== */}
                        {activeMainTab === 'analitico' && (
                            <div className="space-y-3.5 animate-fadeIn">
                                {/* Header do Dashboard */}
                                <div className={`border p-4 rounded-xl shadow-md ${t.cardBg} space-y-3 transition-all`}>
                                    <div className="flex flex-col md:flex-row md:items-center justify-between gap-3 border-b border-slate-800/80 pb-3">
                                        <div>
                                            <h2 className={`text-base font-bold flex items-center gap-2.5 ${t.accentColor}`}>
                                                <i className="fas fa-chart-pie text-lg"></i>
                                                <span>Painel de Controle Analítico & Inteligência de Candidaturas</span>
                                            </h2>
                                            <p className={`text-xs ${t.subText}`}>
                                                Métricas de conversão, histórico de tentativas diárias, distribuição técnica e aderência dos currículos.
                                            </p>
                                        </div>

                                        {/* Controles de Filtro do Dashboard */}
                                        <div className="flex flex-wrap items-center gap-2">
                                            {/* Escopo: Todos, Reais, POC */}
                                            <div className="flex items-center bg-black/40 p-1 rounded-xl border border-slate-800 text-xs">
                                                <span className="text-[10px] uppercase font-bold text-slate-500 px-2">Escopo:</span>
                                                <button
                                                    type="button"
                                                    onClick={() => setAnalyticsScope('all')}
                                                    className={`px-2.5 py-1 rounded-lg text-xs font-semibold transition-all cursor-pointer ${analyticsScope === 'all' ? 'bg-slate-700 text-white shadow-sm' : 'text-slate-400 hover:text-slate-200'
                                                        }`}
                                                >
                                                    Todas ({applications.length})
                                                </button>
                                                <button
                                                    type="button"
                                                    onClick={() => setAnalyticsScope('real')}
                                                    className={`px-2.5 py-1 rounded-lg text-xs font-semibold transition-all cursor-pointer ${analyticsScope === 'real' ? 'bg-emerald-600 text-slate-950 font-bold shadow-sm' : 'text-slate-400 hover:text-emerald-400'
                                                        }`}
                                                >
                                                    Reais ({realCount})
                                                </button>
                                                <button
                                                    type="button"
                                                    onClick={() => setAnalyticsScope('sim')}
                                                    className={`px-2.5 py-1 rounded-lg text-xs font-semibold transition-all cursor-pointer ${analyticsScope === 'sim' ? 'bg-amber-600 text-slate-950 font-bold shadow-sm' : 'text-slate-400 hover:text-amber-400'
                                                        }`}
                                                >
                                                    POCs ({simCount})
                                                </button>
                                            </div>

                                            {/* Período: Tudo, 7d, 24h */}
                                            <div className="flex items-center bg-black/40 p-1 rounded-xl border border-slate-800 text-xs">
                                                <span className="text-[10px] uppercase font-bold text-slate-500 px-2">Período:</span>
                                                <button
                                                    type="button"
                                                    onClick={() => setAnalyticsPeriod('all')}
                                                    className={`px-2.5 py-1 rounded-lg text-xs font-semibold transition-all cursor-pointer ${analyticsPeriod === 'all' ? 'bg-slate-700 text-white shadow-sm' : 'text-slate-400 hover:text-slate-200'
                                                        }`}
                                                >
                                                    Tudo
                                                </button>
                                                <button
                                                    type="button"
                                                    onClick={() => setAnalyticsPeriod('7d')}
                                                    className={`px-2.5 py-1 rounded-lg text-xs font-semibold transition-all cursor-pointer ${analyticsPeriod === '7d' ? 'bg-cyan-700 text-white font-bold shadow-sm' : 'text-slate-400 hover:text-cyan-300'
                                                        }`}
                                                >
                                                    7 Dias
                                                </button>
                                                <button
                                                    type="button"
                                                    onClick={() => setAnalyticsPeriod('24h')}
                                                    className={`px-2.5 py-1 rounded-lg text-xs font-semibold transition-all cursor-pointer ${analyticsPeriod === '24h' ? 'bg-cyan-700 text-white font-bold shadow-sm' : 'text-slate-400 hover:text-cyan-300'
                                                        }`}
                                                >
                                                    24 Horas
                                                </button>
                                            </div>

                                            {/* Sincronizar */}
                                            <button
                                                type="button"
                                                onClick={fetchApplications}
                                                className="px-3 py-1.5 rounded-xl bg-slate-900 hover:bg-slate-800 border border-slate-700 text-slate-200 text-xs font-semibold flex items-center gap-1.5 transition-colors cursor-pointer"
                                                title="Atualizar dados analíticos"
                                            >
                                                <i className="fas fa-sync-alt text-xs text-emerald-400"></i>
                                                <span className="hidden sm:inline">Atualizar</span>
                                            </button>
                                        </div>
                                    </div>

                                    {/* Grid de 5 KPIs Executivos */}
                                    <div className="grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-5 gap-3">
                                        {/* Card 1: Volume de Tentativas */}
                                        <div className="p-3.5 rounded-xl bg-black/40 border border-slate-800 flex flex-col justify-between hover:border-slate-700 transition-all shadow-sm">
                                            <div className="flex items-center justify-between">
                                                <span className="text-[10px] uppercase font-bold text-slate-400 tracking-wider">Tentativas / Vagas</span>
                                                <div className="w-7 h-7 rounded-lg bg-sky-950/70 border border-sky-800 flex items-center justify-center text-sky-400 text-xs">
                                                    <i className="fas fa-crosshairs"></i>
                                                </div>
                                            </div>
                                            <div className="my-1.5">
                                                <div className="text-2xl font-bold font-mono text-slate-100">{analyticsData.total}</div>
                                                <div className="text-[10.5px] text-slate-400 mt-0.5">
                                                    <span className="text-emerald-400 font-bold">{analyticsData.realTot}</span> Reais • <span className="text-amber-400 font-bold">{analyticsData.simTot}</span> Testes
                                                </div>
                                            </div>
                                            <div className="text-[9.5px] text-slate-400 border-t border-slate-800/80 pt-1 flex items-center justify-between gap-1">
                                                <span>
                                                    <strong className="text-slate-200 font-mono">{analyticsData.processadas}</strong> processadas
                                                </span>
                                                <span className="text-sky-400 font-mono" title="Vagas capturadas ou ainda sem tentativa finalizada">
                                                    {analyticsData.naoProcessadas} em fila
                                                </span>
                                            </div>
                                        </div>

                                        {/* Card 2: Taxa de Sucesso / Conversão Real */}
                                        <div
                                            className="p-3.5 rounded-xl bg-black/40 border border-emerald-900/60 flex flex-col justify-between hover:border-emerald-700/80 transition-all shadow-sm"
                                            title={`Fórmula: ${analyticsData.candidatas} efetivadas ÷ ${analyticsData.processadas} processadas (${analyticsData.candidatas} efetivadas + ${analyticsData.revisao} revisão + ${analyticsData.trancadas} trancadas) = ${analyticsData.taxaSucesso}%. As ${analyticsData.naoProcessadas} vagas apenas capturadas/em fila não entram na conta.`}
                                        >
                                            <div className="flex items-center justify-between gap-1">
                                                <div className="flex items-center gap-1.5">
                                                    <span className="text-[10px] uppercase font-bold text-emerald-400 tracking-wider">Taxa de Sucesso</span>
                                                    <span className="px-1.5 py-0.5 rounded bg-emerald-950/90 border border-emerald-800/80 text-[9px] font-mono text-emerald-300 font-bold">
                                                        {analyticsData.candidatas}/{analyticsData.processadas} proc.
                                                    </span>
                                                </div>
                                                <div className="w-7 h-7 rounded-lg bg-emerald-950/80 border border-emerald-700 flex items-center justify-center text-emerald-300 text-xs shrink-0">
                                                    <i className="fas fa-check-double"></i>
                                                </div>
                                            </div>
                                            <div className="my-1.5">
                                                <div className="text-2xl font-bold font-mono text-emerald-400 flex items-baseline gap-1.5">
                                                    <span>{analyticsData.taxaSucesso}%</span>
                                                    <span className="text-[11px] text-slate-400 font-normal">das processadas</span>
                                                </div>
                                                {/* Barra Segmentada: Composição exata das vagas processadas */}
                                                <div className="w-full h-2 bg-slate-800/90 rounded-full overflow-hidden mt-1.5 flex gap-[1px]">
                                                    {analyticsData.pctCandidatasProc > 0 && (
                                                        <div
                                                            className="h-full bg-gradient-to-r from-emerald-500 to-teal-400 transition-all duration-500"
                                                            style={{ width: `${analyticsData.pctCandidatasProc}%` }}
                                                            title={`Efetivadas: ${analyticsData.candidatas} (${analyticsData.pctCandidatasProc.toFixed(1)}%)`}
                                                        ></div>
                                                    )}
                                                    {analyticsData.pctRevisaoProc > 0 && (
                                                        <div
                                                            className="h-full bg-amber-400 transition-all duration-500"
                                                            style={{ width: `${analyticsData.pctRevisaoProc}%` }}
                                                            title={`Requer Revisão: ${analyticsData.revisao} (${analyticsData.pctRevisaoProc.toFixed(1)}%)`}
                                                        ></div>
                                                    )}
                                                    {analyticsData.pctTrancadasProc > 0 && (
                                                        <div
                                                            className="h-full bg-rose-500/90 transition-all duration-500"
                                                            style={{ width: `${analyticsData.pctTrancadasProc}%` }}
                                                            title={`Trancadas: ${analyticsData.trancadas} (${analyticsData.pctTrancadasProc.toFixed(1)}%)`}
                                                        ></div>
                                                    )}
                                                </div>
                                            </div>
                                            <div className="text-[9.5px] text-slate-400 border-t border-slate-800/80 pt-1 flex items-center justify-between gap-1">
                                                <span>
                                                    Confirmadas: <strong className="text-emerald-400 font-mono">{analyticsData.candidatas}</strong>
                                                </span>
                                                <span
                                                    className="text-slate-400 font-mono"
                                                    title={`Taxa global considerando todas as ${analyticsData.total} vagas no radar (inclusive as ${analyticsData.naoProcessadas} ainda na fila)`}
                                                >
                                                    Global: <strong className="text-cyan-300">{analyticsData.taxaGlobal}%</strong> ({analyticsData.candidatas}/{analyticsData.total})
                                                </span>
                                            </div>
                                        </div>

                                        {/* Card 3: Requer Revisão (Gargalos) */}
                                        <div className="p-3.5 rounded-xl bg-black/40 border border-amber-900/60 flex flex-col justify-between hover:border-amber-700/80 transition-all shadow-sm">
                                            <div className="flex items-center justify-between">
                                                <span className="text-[10px] uppercase font-bold text-amber-400 tracking-wider">Requer Revisão</span>
                                                <div className="w-7 h-7 rounded-lg bg-amber-950/80 border border-amber-700 flex items-center justify-center text-amber-300 text-xs">
                                                    <i className="fas fa-exclamation-triangle"></i>
                                                </div>
                                            </div>
                                            <div className="my-1.5">
                                                <div className="text-2xl font-bold font-mono text-amber-400">{analyticsData.revisao}</div>
                                                <div className="text-[10.5px] text-slate-400 mt-0.5">
                                                    Perguntas específicas do recrutador
                                                </div>
                                            </div>
                                            <div className="text-[9.5px] text-slate-400 border-t border-slate-800/80 pt-1 flex items-center justify-between">
                                                <span>Ação necessária:</span>
                                                {analyticsData.revisao > 0 ? (
                                                    <button
                                                        type="button"
                                                        onClick={() => {
                                                            setActiveMainTab('operacional');
                                                            setQuickStatusFilter('Requer Revisão');
                                                        }}
                                                        className="text-amber-400 hover:text-amber-300 font-bold underline cursor-pointer flex items-center gap-1"
                                                    >
                                                        <span>Revisar ({analyticsData.revisao}) ↗</span>
                                                    </button>
                                                ) : (
                                                    <span className="text-slate-500">Nenhuma pendente</span>
                                                )}
                                            </div>
                                        </div>

                                        {/* Card 4: Vagas Trancadas */}
                                        <div className="p-3.5 rounded-xl bg-black/40 border border-rose-900/60 flex flex-col justify-between hover:border-rose-700/80 transition-all shadow-sm">
                                            <div className="flex items-center justify-between">
                                                <span className="text-[10px] uppercase font-bold text-rose-400 tracking-wider">Trancadas</span>
                                                <div className="w-7 h-7 rounded-lg bg-rose-950/80 border border-rose-700 flex items-center justify-center text-rose-300 text-xs">
                                                    <i className="fas fa-lock"></i>
                                                </div>
                                            </div>
                                            <div className="my-1.5">
                                                <div className="text-2xl font-bold font-mono text-rose-400">{analyticsData.trancadas}</div>
                                                <div className="text-[10.5px] text-slate-400 mt-0.5">
                                                    Encerradas no LinkedIn
                                                </div>
                                            </div>
                                            <div className="text-[9.5px] text-slate-500 border-t border-slate-800/80 pt-1 flex items-center justify-between">
                                                <span>Economia de tempo:</span>
                                                <span className="text-rose-400 font-mono">Ignoradas com sucesso</span>
                                            </div>
                                        </div>

                                        {/* Card 5: Média Diária & Ritmo */}
                                        <div className="p-3.5 rounded-xl bg-black/40 border border-purple-900/60 flex flex-col justify-between hover:border-purple-700/80 transition-all shadow-sm">
                                            <div className="flex items-center justify-between">
                                                <span className="text-[10px] uppercase font-bold text-purple-400 tracking-wider">Média Diária</span>
                                                <div className="w-7 h-7 rounded-lg bg-purple-950/80 border border-purple-700 flex items-center justify-center text-purple-300 text-xs">
                                                    <i className="fas fa-tachometer-alt"></i>
                                                </div>
                                            </div>
                                            <div className="my-1.5">
                                                <div className="text-2xl font-bold font-mono text-purple-300 flex items-baseline gap-1">
                                                    <span>{analyticsData.mediaDiaria}</span>
                                                    <span className="text-xs text-slate-400 font-normal">vagas/dia</span>
                                                </div>
                                                <div className="text-[10.5px] text-slate-400 mt-0.5">
                                                    Em {analyticsData.activeDaysCount} dia(s) com atividade
                                                </div>
                                            </div>
                                            <div className="text-[9.5px] text-slate-500 border-t border-slate-800/80 pt-1 flex items-center justify-between">
                                                <span>Total de tentativas:</span>
                                                <span className="text-purple-400 font-mono font-bold">{analyticsData.total}</span>
                                            </div>
                                        </div>
                                    </div>

                                    {/* Raio-X do Funil: Explicação Visual Transparente da Conta */}
                                    <div className="mt-1 px-3.5 py-2.5 rounded-xl bg-black/50 border border-emerald-900/50 flex flex-col xl:flex-row xl:items-center justify-between gap-2.5 text-[11px]">
                                        <div className="flex flex-wrap items-center gap-1.5">
                                            <span className="inline-flex items-center gap-1.5 text-[10px] uppercase tracking-wider font-bold text-emerald-400 mr-1">
                                                <i className="fas fa-calculator"></i>
                                                <span>Raio-X da Conta:</span>
                                            </span>

                                            <span className="inline-flex items-center gap-1 px-2 py-0.5 rounded-md bg-slate-900 border border-slate-700/80 text-slate-200 font-mono">
                                                <strong className="text-white">{analyticsData.total}</strong>
                                                <span className="text-[10px] text-slate-400 font-sans">no radar</span>
                                            </span>

                                            {analyticsData.naoProcessadas > 0 && (
                                                <>
                                                    <span className="text-slate-500 font-mono">−</span>
                                                    <span
                                                        className="inline-flex items-center gap-1 px-2 py-0.5 rounded-md bg-sky-950/60 border border-dashed border-sky-700/80 text-sky-300 font-mono"
                                                        title="Vagas apenas capturadas/em espera ainda não foram processadas pelo robô, por isso ficam fora da taxa de sucesso"
                                                    >
                                                        <strong>{analyticsData.naoProcessadas}</strong>
                                                        <span className="text-[10px] font-sans">em fila/capturadas</span>
                                                    </span>
                                                </>
                                            )}

                                            <span className="text-slate-500 font-mono">=</span>

                                            <span className="inline-flex items-center gap-1 px-2 py-0.5 rounded-md bg-emerald-950/50 border border-emerald-700/70 text-emerald-200 font-mono">
                                                <strong className="text-emerald-300">{analyticsData.processadas}</strong>
                                                <span className="text-[10px] text-emerald-300/80 font-sans">processadas (base)</span>
                                            </span>

                                            <i className="fas fa-arrow-right text-[9px] text-slate-500 mx-0.5"></i>

                                            <span className="inline-flex items-center gap-1 px-2 py-0.5 rounded-md bg-emerald-950/90 border border-emerald-500/60 text-emerald-300 font-mono font-bold">
                                                <i className="fas fa-check text-[9px]"></i>
                                                <span>{analyticsData.candidatas} efetivadas</span>
                                            </span>

                                            {analyticsData.revisao > 0 && (
                                                <span className="inline-flex items-center gap-1 px-2 py-0.5 rounded-md bg-amber-950/70 border border-amber-700/70 text-amber-300 font-mono">
                                                    <i className="fas fa-exclamation-triangle text-[9px]"></i>
                                                    <span>{analyticsData.revisao} revisão</span>
                                                </span>
                                            )}

                                            {analyticsData.trancadas > 0 && (
                                                <span className="inline-flex items-center gap-1 px-2 py-0.5 rounded-md bg-rose-950/70 border border-rose-700/70 text-rose-300 font-mono">
                                                    <i className="fas fa-lock text-[9px]"></i>
                                                    <span>{analyticsData.trancadas} trancadas</span>
                                                </span>
                                            )}
                                        </div>

                                        <div className="flex flex-wrap items-center gap-2 font-mono text-[10.5px] xl:border-l xl:border-slate-800 xl:pl-3 shrink-0">
                                            <span className="px-2 py-0.5 rounded bg-emerald-950/80 border border-emerald-700/70 text-emerald-300 font-bold">
                                                {analyticsData.candidatas} ÷ {analyticsData.processadas} = {analyticsData.taxaSucesso}%
                                            </span>
                                            <span className="text-slate-500">•</span>
                                            <span className="text-slate-400" title="Efetivação sobre todas as vagas no radar (incluindo fila)">
                                                Global: <strong className="text-cyan-300">{analyticsData.candidatas} ÷ {analyticsData.total} = {analyticsData.taxaGlobal}%</strong>
                                            </span>
                                        </div>
                                    </div>
                                </div>

                                {/* ======================================================== */}
                                {/* CARD DESTAQUE: AS 19 VAGAS REAIS EFETIVADAS (FIFIT FIFIT) */}
                                {/* ======================================================== */}
                                <div className="border border-emerald-600/70 bg-gradient-to-br from-[#02180e] via-[#031d11] to-[#01140b] p-4 rounded-xl shadow-xl shadow-emerald-950/30 space-y-3 transition-all">
                                    <div className="flex flex-col sm:flex-row sm:items-center justify-between gap-2 border-b border-emerald-800/60 pb-2.5">
                                        <div className="flex items-center gap-2.5">
                                            <div className="w-8 h-8 rounded-lg bg-emerald-500/20 border border-emerald-500 text-emerald-400 flex items-center justify-center font-bold text-sm shadow-sm">
                                                <i className="fas fa-check-circle"></i>
                                            </div>
                                            <div>
                                                <div className="flex items-center gap-2">
                                                    <h3 className="text-xs sm:text-sm font-bold text-emerald-300 uppercase tracking-wide flex items-center gap-1.5">
                                                        <span>Listinha Rápida Fifit Fifit: Vagas Reais Efetivadas</span>
                                                    </h3>
                                                    <span className="px-2 py-0.5 rounded-full bg-emerald-500 text-slate-950 font-black text-xs font-mono shadow-sm">
                                                        {realCandidatasList.length} vagas
                                                    </span>
                                                    <span className="text-[10px] text-emerald-400/80 font-mono hidden md:inline">
                                                        (100% Candidaturas Reais • Zero Testes Fake)
                                                    </span>
                                                </div>
                                                <p className="text-[11px] text-emerald-400/70">
                                                    Todas as candidaturas reais finalizadas com formulário submetido e confirmação oficial do LinkedIn.
                                                </p>
                                            </div>
                                        </div>

                                        <div className="flex items-center gap-2">
                                            <button
                                                type="button"
                                                onClick={() => {
                                                    setActiveMainTab('operacional');
                                                    setListFilter('real');
                                                    setQuickStatusFilter('Candidatada');
                                                    setGridSearch('');
                                                    setQuickStackFilter('all');
                                                    setColumnFilters({});
                                                }}
                                                className="px-3 py-1.5 rounded-lg bg-emerald-600 hover:bg-emerald-500 text-slate-950 font-bold text-xs flex items-center gap-1.5 shadow-sm active:scale-95 transition-all cursor-pointer"
                                                title="Filtrar e abrir estas 19 vagas na tabela operacional do JobHunter"
                                            >
                                                <i className="fas fa-table text-xs"></i>
                                                <span>Ver na Tabela Principal</span>
                                                <i className="fas fa-arrow-right text-[10px]"></i>
                                            </button>

                                            <button
                                                type="button"
                                                onClick={() => setShowFifitList(!showFifitList)}
                                                className="px-2.5 py-1.5 rounded-lg bg-emerald-950/80 hover:bg-emerald-900 border border-emerald-700/80 text-emerald-300 text-xs font-semibold flex items-center gap-1 cursor-pointer transition-colors"
                                                title={showFifitList ? "Recolher listinha rápida" : "Expandir listinha rápida"}
                                            >
                                                <i className={`fas fa-chevron-${showFifitList ? 'up' : 'down'}`}></i>
                                                <span>{showFifitList ? 'Recolher' : 'Expandir'}</span>
                                            </button>
                                        </div>
                                    </div>

                                    {showFifitList && (
                                        <div className="grid grid-cols-1 md:grid-cols-2 xl:grid-cols-3 gap-2.5 max-h-[420px] overflow-y-auto custom-scroll pr-1">
                                            {realCandidatasList.length === 0 ? (
                                                <div className="col-span-3 text-center py-6 text-slate-400 text-xs">
                                                    Nenhuma vaga real com status 'Candidatada' registrada ainda.
                                                </div>
                                            ) : (
                                                realCandidatasList.map((job) => {
                                                    const isEn = (job.resumeUsed && job.resumeUsed.includes('_EN')) || false;
                                                    const isSelected = selectedJobId === job.id;
                                                    return (
                                                        <div
                                                            key={job.id}
                                                            onClick={() => setSelectedJobId(isSelected ? null : job.id)}
                                                            title={isSelected ? "Vaga em destaque (Clique para desmarcar)" : "Clique para dar destaque a esta vaga"}
                                                            className={`p-3 rounded-lg cursor-pointer transition-all shadow-sm flex flex-col justify-between group ${isSelected
                                                                    ? 'bg-emerald-950/80 border-2 border-emerald-400 ring-2 ring-emerald-500/50 shadow-[0_0_20px_rgba(16,185,129,0.3)] scale-[1.01] row-selected-highlight'
                                                                    : 'bg-black/50 border border-emerald-800/70 hover:border-emerald-500/90 hover:bg-emerald-950/20'
                                                                }`}
                                                        >
                                                            <div>
                                                                <div className="flex items-start justify-between gap-1.5 mb-1.5">
                                                                    <span className={`px-1.5 py-0.5 rounded font-mono text-[10px] font-bold flex items-center gap-1 ${isSelected ? 'bg-emerald-400 text-slate-950 font-black ring-1 ring-emerald-200' : 'bg-emerald-950 text-emerald-300 border border-emerald-700'
                                                                        }`}>
                                                                        #{job.id}
                                                                        {isSelected && <i className="fas fa-bullseye text-[8.5px]"></i>}
                                                                    </span>
                                                                    <span className="px-2 py-0.5 rounded bg-emerald-500/20 text-emerald-300 border border-emerald-600 text-[9.5px] font-bold flex items-center gap-1">
                                                                        <i className="fas fa-check text-[8px]"></i>
                                                                        <span>Candidatada</span>
                                                                    </span>
                                                                </div>

                                                                <h4 className={`text-xs font-bold transition-colors line-clamp-1 ${isSelected ? 'text-emerald-200 font-extrabold' : 'text-slate-100 group-hover:text-emerald-300'
                                                                    }`} title={job.jobTitle}>
                                                                    {job.jobTitle}
                                                                </h4>

                                                                <div className="text-[11px] text-slate-300 flex items-center gap-1.5 mt-0.5 truncate">
                                                                    <span className={`font-semibold ${isSelected ? 'text-emerald-300' : 'text-emerald-400'}`}>{job.company || 'Empresa Confidencial'}</span>
                                                                    <span className="text-slate-500">•</span>
                                                                    <span className="text-slate-400 text-[10.5px]">{job.location || 'Remoto'}</span>
                                                                </div>

                                                                <div className="mt-2 pt-2 border-t border-slate-800/80 flex flex-wrap items-center gap-1.5 text-[9.5px]">
                                                                    <span className="px-1.5 py-0.5 rounded bg-slate-900 border border-slate-800 text-sky-300 font-mono">
                                                                        {(job.detectedStack || 'DotNet').replace('DotNet_', '.NET ')}
                                                                    </span>
                                                                    <span className={`px-1.5 py-0.5 rounded font-mono font-bold ${isEn ? 'bg-cyan-950 text-cyan-300 border border-cyan-800' : 'bg-emerald-950 text-emerald-300 border border-emerald-800'
                                                                        }`}>
                                                                        {isEn ? 'CV EN' : 'CV PT'}
                                                                    </span>
                                                                    <span className="text-slate-500 font-mono text-[9px] ml-auto" title={job.appliedAt ? `Candidatada em: ${new Date(job.appliedAt).toLocaleString('pt-BR')}` : `Capturada em: ${new Date(job.createdAt).toLocaleString('pt-BR')}`}>
                                                                        {(job.appliedAt || job.createdAt) ? new Date(job.appliedAt || job.createdAt).toLocaleDateString('pt-BR', { day: '2-digit', month: '2-digit' }) : '-'}
                                                                    </span>
                                                                </div>
                                                            </div>

                                                            <div className="mt-2.5 pt-2 border-t border-emerald-900/40 flex items-center justify-between">
                                                                <span className="text-[9.5px] text-slate-400 truncate max-w-[150px]" title={job.resumeUsed}>
                                                                    <i className="fas fa-file-alt text-slate-500 mr-1 text-[8.5px]"></i>
                                                                    {job.resumeUsed ? job.resumeUsed.replace('Bruno_Nascimento_CV_', '').replace('.docx', '') : 'CV Padrão'}
                                                                </span>

                                                                <div className="flex items-center gap-1.5">
                                                                    {(job.status === 'Requer Revisão' || job.status === 'Capturada') && (
                                                                        <button
                                                                            type="button"
                                                                            onClick={(e) => { e.stopPropagation(); setSelectedJobId(job.id); handleRetryApplication(job.id, job.jobTitle); }}
                                                                            disabled={isRunning || retryingJobId === job.id}
                                                                            className={`inline-flex items-center gap-1 px-2 py-0.5 rounded text-[9.5px] font-bold shadow-sm transition-all disabled:opacity-40 disabled:cursor-not-allowed hover:scale-105 active:scale-95 ${
                                                                                job.status === 'Capturada'
                                                                                    ? 'bg-blue-950/90 hover:bg-blue-900 text-blue-300 border border-blue-500/80'
                                                                                    : 'bg-indigo-950/90 hover:bg-indigo-900 text-indigo-300 border border-indigo-500/80'
                                                                            }`}
                                                                            title={job.status === 'Capturada' ? "Disparar candidatura automática no Chromium para esta vaga capturada" : "Tentar enviar candidatura novamente de forma assistida no Chromium"}
                                                                        >
                                                                            <i className={`fas ${job.status === 'Capturada' ? 'fa-bolt' : 'fa-redo-alt'} text-[8px]`}></i>
                                                                            <span>Insistir</span>
                                                                        </button>
                                                                    )}
                                                                    {job.jobUrl ? (
                                                                        <a
                                                                            href={job.jobUrl}
                                                                            target="_blank"
                                                                            rel="noopener noreferrer"
                                                                            onClick={(e) => { e.stopPropagation(); setSelectedJobId(job.id); }}
                                                                            className="inline-flex items-center gap-1 px-2.5 py-1 rounded-md bg-emerald-900/60 hover:bg-emerald-800 text-emerald-200 border border-emerald-700 text-[10px] font-bold shadow-sm transition-all"
                                                                            title="Abrir vaga diretamente no LinkedIn"
                                                                        >
                                                                            <span>LinkedIn</span>
                                                                            <i className="fas fa-external-link-alt text-[8px]"></i>
                                                                        </a>
                                                                    ) : (
                                                                        <span className="text-slate-600 text-[9px]">-</span>
                                                                    )}
                                                                </div>
                                                            </div>
                                                        </div>
                                                    );
                                                })
                                            )}
                                        </div>
                                    )}
                                </div>

                                {/* Grid de Gráficos (2x2) */}
                                <div className="grid grid-cols-1 lg:grid-cols-12 gap-3.5">
                                    {/* Gráfico 1: Tentativas por Dia (Linha do Tempo) */}
                                    <div className={`lg:col-span-8 border p-4 rounded-xl shadow-md ${t.cardBg} flex flex-col justify-between`}>
                                        <div className="flex items-center justify-between border-b border-slate-800/80 pb-2 mb-3">
                                            <div className="flex items-center gap-2">
                                                <i className="fas fa-calendar-alt text-emerald-400 text-xs"></i>
                                                <h3 className="text-xs font-bold uppercase tracking-wider text-slate-200">
                                                    Volume de Tentativas por Dia & Evolução
                                                </h3>
                                            </div>
                                            <span className="text-[10.5px] text-slate-400 font-mono">
                                                {analyticsData.dailyStats.length} dias registrados
                                            </span>
                                        </div>

                                        <div className="h-72 w-full">
                                            {analyticsData.dailyStats.length > 0 ? (
                                                <ChartCanvas
                                                    id="dailyChart"
                                                    type="bar"
                                                    data={dailyChartData}
                                                    options={dailyChartOptions}
                                                    height="h-72"
                                                />
                                            ) : (
                                                <div className="h-full flex items-center justify-center text-slate-500 text-xs">
                                                    Nenhum dado registrado para o período selecionado.
                                                </div>
                                            )}
                                        </div>

                                        <div className="mt-2 pt-2 border-t border-slate-800/80 flex items-center justify-between text-[10px] text-slate-400">
                                            <span>Mostra o volume total de tentativas dia a dia e o desfecho de cada uma</span>
                                            <span className="text-emerald-400 font-mono font-bold">Média: {analyticsData.mediaDiaria} tentativas/dia</span>
                                        </div>
                                    </div>

                                    {/* Gráfico 2: Desfecho & Proporção de Status (Donut) */}
                                    <div className={`lg:col-span-4 border p-4 rounded-xl shadow-md ${t.cardBg} flex flex-col justify-between`}>
                                        <div className="flex items-center justify-between border-b border-slate-800/80 pb-2 mb-3">
                                            <div className="flex items-center gap-2">
                                                <i className="fas fa-chart-pie text-cyan-400 text-xs"></i>
                                                <h3 className="text-xs font-bold uppercase tracking-wider text-slate-200">
                                                    Taxa de Conversão & Status
                                                </h3>
                                            </div>
                                            <span className="text-[10px] px-2 py-0.5 rounded bg-emerald-950 text-emerald-400 border border-emerald-800 font-mono font-bold">
                                                {analyticsData.taxaSucesso}% Sucesso
                                            </span>
                                        </div>

                                        <div className="relative h-72 w-full flex items-center justify-center">
                                            {analyticsData.total > 0 ? (
                                                <>
                                                    <ChartCanvas
                                                        id="statusChart"
                                                        type="doughnut"
                                                        data={statusChartData}
                                                        options={statusChartOptions}
                                                        height="h-72"
                                                    />
                                                    {/* Badge Central no Donut */}
                                                    <div className="absolute inset-0 flex flex-col items-center justify-center pointer-events-none pb-7">
                                                        <span className="text-2xl font-bold font-mono text-emerald-400">
                                                            {analyticsData.taxaSucesso}%
                                                        </span>
                                                        <span className="text-[10px] text-slate-400 uppercase tracking-wider">
                                                            Efetivação
                                                        </span>
                                                        <span className="text-[9.5px] font-mono text-emerald-300/80 mt-0.5">
                                                            {analyticsData.candidatas}/{analyticsData.processadas} proc.
                                                        </span>
                                                    </div>
                                                </>
                                            ) : (
                                                <div className="h-full flex items-center justify-center text-slate-500 text-xs">
                                                    Sem registros no período.
                                                </div>
                                            )}
                                        </div>

                                        <div className="mt-2 pt-2 border-t border-slate-800/80 text-[10px] text-slate-400 text-center space-y-0.5">
                                            <div>
                                                <strong className="text-emerald-400 font-mono">{analyticsData.candidatas}</strong> de <strong className="text-slate-200 font-mono">{analyticsData.processadas}</strong> vagas processadas foram efetivadas
                                            </div>
                                            <div className="text-[9.5px] text-slate-500 font-mono">
                                                {analyticsData.naoProcessadas} em fila/capturadas fora do cálculo • Global: {analyticsData.taxaGlobal}% ({analyticsData.candidatas}/{analyticsData.total})
                                            </div>
                                        </div>
                                    </div>

                                    {/* Gráfico 3: Demanda por Stack Técnica */}
                                    <div className={`lg:col-span-6 border p-4 rounded-xl shadow-md ${t.cardBg} flex flex-col justify-between`}>
                                        <div className="flex items-center justify-between border-b border-slate-800/80 pb-2 mb-3">
                                            <div className="flex items-center gap-2">
                                                <i className="fas fa-layer-group text-sky-400 text-xs"></i>
                                                <h3 className="text-xs font-bold uppercase tracking-wider text-slate-200">
                                                    Demanda por Stack Técnica (.NET)
                                                </h3>
                                            </div>
                                            <span className="text-[10px] text-slate-400 font-mono">React vs Angular vs Backend</span>
                                        </div>

                                        <div className="h-64 w-full">
                                            <ChartCanvas
                                                id="stackChart"
                                                type="bar"
                                                data={stackChartData}
                                                options={stackChartOptions}
                                                height="h-64"
                                            />
                                        </div>

                                        <div className="mt-2 pt-2 border-t border-slate-800/80 flex items-center justify-between text-[10px] text-slate-400">
                                            <span>Compara o volume identificado com as candidaturas concluídas</span>
                                            <span className="text-sky-400 font-mono">3 stacks rastreadas</span>
                                        </div>
                                    </div>

                                    {/* Gráfico 4: Currículos Utilizados (CVs) */}
                                    <div className={`lg:col-span-6 border p-4 rounded-xl shadow-md ${t.cardBg} flex flex-col justify-between`}>
                                        <div className="flex items-center justify-between border-b border-slate-800/80 pb-2 mb-3">
                                            <div className="flex items-center gap-2">
                                                <i className="fas fa-file-alt text-amber-400 text-xs"></i>
                                                <h3 className="text-xs font-bold uppercase tracking-wider text-slate-200">
                                                    Aderência dos Currículos (CVs)
                                                </h3>
                                            </div>
                                            <span className="text-[10px] text-slate-400 font-mono">Nacional (PT) vs Internacional (EN)</span>
                                        </div>

                                        <div className="h-64 w-full">
                                            <ChartCanvas
                                                id="cvChart"
                                                type="bar"
                                                data={cvChartData}
                                                options={cvChartOptions}
                                                height="h-64"
                                            />
                                        </div>

                                        <div className="mt-2 pt-2 border-t border-slate-800/80 flex items-center justify-between text-[10px] text-slate-400">
                                            <span className="flex items-center gap-2">
                                                <span className="inline-block w-2 h-2 rounded bg-emerald-500"></span> Nacional (PT)
                                                <span className="inline-block w-2 h-2 rounded bg-cyan-500 ml-2"></span> Internacional (EN)
                                            </span>
                                            <span className="text-emerald-400 font-mono font-bold">{analyticsData.cvStats.length} CVs acionados</span>
                                        </div>
                                    </div>
                                </div>

                                {/* Funil de Conversão Ponta a Ponta */}
                                <div className={`border p-4 rounded-xl shadow-md ${t.cardBg} space-y-3`}>
                                    <div className="flex items-center justify-between border-b border-slate-800/80 pb-2">
                                        <div className="flex items-center gap-2">
                                            <i className="fas fa-filter text-emerald-400 text-xs"></i>
                                            <h3 className="text-xs font-bold uppercase tracking-wider text-slate-200">
                                                Funil de Conversão & Pipeline da Automação
                                            </h3>
                                        </div>
                                        <span className="text-[10px] text-slate-400 font-mono">Eficiência Passo a Passo</span>
                                    </div>

                                    <div className="grid grid-cols-1 md:grid-cols-4 gap-3">
                                        {/* Etapa 1 */}
                                        <div className="p-3.5 rounded-xl bg-black/40 border border-slate-800 relative overflow-hidden">
                                            <div className="flex items-center justify-between text-xs mb-1.5">
                                                <span className="font-bold text-sky-400">1. Descoberta & Captura</span>
                                                <span className="font-mono text-slate-200 font-bold">{analyticsData.total}</span>
                                            </div>
                                            <div className="w-full h-2 bg-slate-800 rounded-full overflow-hidden mb-2">
                                                <div className="h-full bg-sky-500 w-full rounded-full"></div>
                                            </div>
                                            <p className="text-[10px] text-slate-400">Vagas encontradas no LinkedIn Easy Apply</p>
                                            <div className="mt-2.5">
                                                <span className="text-[9.5px] px-2 py-0.5 rounded bg-sky-950 text-sky-300 border border-sky-800 font-mono font-bold">100% Base Inicial</span>
                                            </div>
                                        </div>

                                        {/* Etapa 2 */}
                                        <div className="p-3.5 rounded-xl bg-black/40 border border-slate-800 relative overflow-hidden">
                                            <div className="flex items-center justify-between text-xs mb-1.5">
                                                <span className="font-bold text-indigo-400">2. Super Filtros Booleanos</span>
                                                <span className="font-mono text-slate-200 font-bold">{analyticsData.total}</span>
                                            </div>
                                            <div className="w-full h-2 bg-slate-800 rounded-full overflow-hidden mb-2">
                                                <div className="h-full bg-indigo-500 w-[95%] rounded-full"></div>
                                            </div>
                                            <p className="text-[10px] text-slate-400">Sem palavras negativas (Júnior, Trainee, PHP...)</p>
                                            <div className="mt-2.5">
                                                <span className="text-[9.5px] px-2 py-0.5 rounded bg-indigo-950 text-indigo-300 border border-indigo-800 font-mono font-bold">Filtros Rigorosos</span>
                                            </div>
                                        </div>

                                        {/* Etapa 3 */}
                                        <div className="p-3.5 rounded-xl bg-black/40 border border-slate-800 relative overflow-hidden">
                                            <div className="flex items-center justify-between text-xs mb-1.5">
                                                <span className="font-bold text-amber-400">3. Processadas no Playwright</span>
                                                <span className="font-mono text-slate-200 font-bold">{analyticsData.processadas}</span>
                                            </div>
                                            <div className="w-full h-2 bg-slate-800 rounded-full overflow-hidden mb-2">
                                                <div
                                                    className="h-full bg-amber-500 rounded-full"
                                                    style={{ width: `${analyticsData.total > 0 ? (analyticsData.processadas / analyticsData.total) * 100 : 0}%` }}
                                                ></div>
                                            </div>
                                            <p className="text-[10px] text-slate-400">Formulários abertos e resolvidos com IA Copilot</p>
                                            <div className="mt-2.5">
                                                <span className="text-[9.5px] px-2 py-0.5 rounded bg-amber-950 text-amber-300 border border-amber-800 font-mono font-bold">
                                                    {analyticsData.total > 0 ? ((analyticsData.processadas / analyticsData.total) * 100).toFixed(0) : 0}% Avanço
                                                </span>
                                            </div>
                                        </div>

                                        {/* Etapa 4 */}
                                        <div className="p-3.5 rounded-xl bg-black/40 border border-emerald-800/80 relative overflow-hidden">
                                            <div className="flex items-center justify-between text-xs mb-1.5">
                                                <span className="font-bold text-emerald-400">4. Candidatura Confirmada</span>
                                                <span className="font-mono text-emerald-300 font-bold">{analyticsData.candidatas}</span>
                                            </div>
                                            <div className="w-full h-2 bg-slate-800 rounded-full overflow-hidden mb-2">
                                                <div
                                                    className="h-full bg-emerald-500 rounded-full"
                                                    style={{ width: `${analyticsData.total > 0 ? (analyticsData.candidatas / analyticsData.total) * 100 : 0}%` }}
                                                ></div>
                                            </div>
                                            <p className="text-[10px] text-slate-400">Validadas com tela de sucesso oficial do LinkedIn</p>
                                            <div className="mt-2.5">
                                                <span className="text-[9.5px] px-2 py-0.5 rounded bg-emerald-950 text-emerald-300 border border-emerald-700 font-mono font-bold">
                                                    {analyticsData.taxaSucesso}% Efetivação
                                                </span>
                                            </div>
                                        </div>
                                    </div>
                                </div>

                                {/* Inteligência de Empresas & Insights Estratégicos */}
                                <div className="grid grid-cols-1 lg:grid-cols-12 gap-3.5">
                                    {/* Top Empresas */}
                                    <div className={`lg:col-span-8 border p-4 rounded-xl shadow-md ${t.cardBg} space-y-3`}>
                                        <div className="flex items-center justify-between border-b border-slate-800/80 pb-2">
                                            <div className="flex items-center gap-2">
                                                <i className="fas fa-building text-sky-400 text-xs"></i>
                                                <h3 className="text-xs font-bold uppercase tracking-wider text-slate-200">
                                                    Empresas Mais Frequentes no seu Perfil
                                                </h3>
                                            </div>
                                            <span className="text-[10px] text-slate-400 font-mono">Ranking de Recrutadores</span>
                                        </div>

                                        <div className="overflow-x-auto">
                                            <table className="w-full text-left text-xs">
                                                <thead>
                                                    <tr className="border-b border-slate-800 text-[10px] uppercase font-bold text-slate-400">
                                                        <th className="py-2 px-2.5">Empresa</th>
                                                        <th className="py-2 px-2.5">Localização</th>
                                                        <th className="py-2 px-2.5 text-center">Vagas</th>
                                                        <th className="py-2 px-2.5 text-center">Sucesso</th>
                                                        <th className="py-2 px-2.5">Último Status</th>
                                                    </tr>
                                                </thead>
                                                <tbody className="divide-y divide-slate-800/60">
                                                    {analyticsData.topCompanies.map((comp, idx) => (
                                                        <tr key={idx} className="hover:bg-slate-800/40 transition-colors">
                                                            <td className="py-2 px-2.5 font-semibold text-slate-200">
                                                                {comp.name}
                                                            </td>
                                                            <td className="py-2 px-2.5 text-slate-400 text-[11px] truncate max-w-[150px]">
                                                                {comp.location}
                                                            </td>
                                                            <td className="py-2 px-2.5 text-center font-mono font-bold text-slate-200">
                                                                {comp.total}
                                                            </td>
                                                            <td className="py-2 px-2.5 text-center font-mono font-bold text-emerald-400">
                                                                {comp.candidatas}
                                                            </td>
                                                            <td className="py-2 px-2.5">
                                                                {getStatusBadge(comp.lastStatus)}
                                                            </td>
                                                        </tr>
                                                    ))}
                                                </tbody>
                                            </table>
                                        </div>
                                    </div>

                                    {/* Insights e Recomendações da IA */}
                                    <div className={`lg:col-span-4 border p-4 rounded-xl shadow-md ${t.cardBg} space-y-3 flex flex-col justify-between`}>
                                        <div>
                                            <div className="flex items-center justify-between border-b border-slate-800/80 pb-2 mb-3">
                                                <div className="flex items-center gap-2">
                                                    <i className="fas fa-lightbulb text-amber-400 text-xs"></i>
                                                    <h3 className="text-xs font-bold uppercase tracking-wider text-slate-200">
                                                        Insights do JobHunter AI
                                                    </h3>
                                                </div>
                                                <span className="text-[10px] text-amber-400 font-mono font-bold">Diagnóstico</span>
                                            </div>

                                            <div className="space-y-2.5">
                                                <div className="p-3 rounded-lg bg-black/40 border border-slate-800 text-xs space-y-1">
                                                    <div className="font-bold text-emerald-400 flex items-center gap-1.5">
                                                        <i className="fas fa-bullseye text-[10px]"></i>
                                                        <span>Efetividade Geral</span>
                                                    </div>
                                                    <p className="text-[11px] text-slate-300">
                                                        Sua taxa de efetivação está em <strong className="text-emerald-400">{analyticsData.taxaSucesso}%</strong> (<strong className="font-mono text-emerald-300">{analyticsData.candidatas}/{analyticsData.processadas}</strong> processadas) e <strong className="text-cyan-300 font-mono">{analyticsData.taxaGlobal}%</strong> sobre o total de {analyticsData.total} vagas no radar.
                                                    </p>
                                                </div>

                                                <div className="p-3 rounded-lg bg-black/40 border border-cyan-900/60 text-xs space-y-1.5">
                                                    <div className="font-bold text-cyan-400 flex items-center justify-between">
                                                        <span className="flex items-center gap-1.5">
                                                            <i className="fas fa-microchip text-[10px]"></i>
                                                            <span>Motor IA DeepSeek</span>
                                                        </span>
                                                        <span className="text-[9px] font-mono px-1.5 py-0.5 rounded bg-cyan-950 text-cyan-300 border border-cyan-800/80">API</span>
                                                    </div>
                                                    <p className="text-[11px] text-slate-300">
                                                        Acompanhe o consumo de tokens, custos e volume de requisições em tempo real no console oficial da DeepSeek.
                                                    </p>
                                                    <a
                                                        href="https://platform.deepseek.com/usage"
                                                        target="_blank"
                                                        rel="noopener noreferrer"
                                                        className="inline-flex items-center gap-1.5 text-[11px] font-semibold text-cyan-300 hover:text-cyan-200 underline underline-offset-2 transition-colors"
                                                    >
                                                        <span>Abrir platform.deepseek.com/usage</span>
                                                        <i className="fas fa-external-link-alt text-[9px]"></i>
                                                    </a>
                                                </div>

                                                <div className="p-3 rounded-lg bg-black/40 border border-slate-800 text-xs space-y-1">
                                                    <div className="font-bold text-amber-400 flex items-center gap-1.5">
                                                        <i className="fas fa-tasks text-[10px]"></i>
                                                        <span>Oportunidades Pendentes</span>
                                                    </div>
                                                    <p className="text-[11px] text-slate-300">
                                                        Você possui <strong className="text-amber-400">{analyticsData.revisao}</strong> vagas em "Requer Revisão". Elas contêm perguntas customizadas que você pode responder ou insistir.
                                                    </p>
                                                </div>

                                                <div className="p-3 rounded-lg bg-black/40 border border-slate-800 text-xs space-y-1">
                                                    <div className="font-bold text-sky-400 flex items-center gap-1.5">
                                                        <i className="fas fa-code text-[10px]"></i>
                                                        <span>Stack Mais Frequente</span>
                                                    </div>
                                                    <p className="text-[11px] text-slate-300">
                                                        O perfil com maior volume no seu radar é <strong>.NET Backend & React</strong>. Todos os currículos estão sendo selecionados pelo novo seletor raio-X!
                                                    </p>
                                                </div>
                                            </div>
                                        </div>

                                        <div className="pt-3 border-t border-slate-800/80">
                                            <button
                                                type="button"
                                                onClick={() => setActiveMainTab('operacional')}
                                                className="w-full py-2 px-3 rounded-xl bg-emerald-600 hover:bg-emerald-500 text-slate-950 font-bold text-xs flex items-center justify-center gap-2 transition-all shadow-md cursor-pointer"
                                            >
                                                <i className="fas fa-arrow-left"></i>
                                                <span>Voltar para Operação Hunter</span>
                                            </button>
                                        </div>
                                    </div>
                                </div>
                            </div>
                        )}
                    </main>

                    {/* Video Player Modal */}
                    {showVideoModal && (
                        <div className="fixed inset-0 z-50 bg-black/85 backdrop-blur-md flex items-center justify-center p-4">
                            <div className={`max-w-4xl w-full border rounded-2xl p-5 shadow-2xl ${t.cardBg} space-y-3.5 animate-fadeIn`}>
                                <div className="flex items-center justify-between border-b border-slate-800 pb-3">
                                    <div className="flex items-center gap-2.5">
                                        <div className="w-8 h-8 rounded-lg bg-purple-950 border border-purple-600 flex items-center justify-center text-purple-300">
                                            <i className="fas fa-video"></i>
                                        </div>
                                        <div>
                                            <h3 className="font-bold text-sm text-slate-100">
                                                Gravação em Vídeo da Última Aplicação
                                            </h3>
                                            <p className="text-[10.5px] text-slate-400">
                                                Auto-captura em tempo real da sessão do Playwright
                                            </p>
                                        </div>
                                    </div>
                                    <button
                                        onClick={() => setShowVideoModal(false)}
                                        className="text-slate-400 hover:text-white px-3 py-1 rounded-lg bg-black/40 hover:bg-black/60 border border-slate-800 text-xs transition-colors"
                                    >
                                        <i className="fas fa-times mr-1"></i> Fechar
                                    </button>
                                </div>

                                <div className="aspect-video bg-black rounded-xl overflow-hidden border border-slate-800 flex items-center justify-center shadow-inner">
                                    {videoStatus.exists ? (
                                        <video
                                            controls
                                            autoPlay
                                            key={videoStatus.updatedAt}
                                            src={`/recordings/latest_application.webm?t=${new Date(videoStatus.updatedAt).getTime()}`}
                                            className="w-full h-full object-contain"
                                        >
                                            Seu navegador não suporta a tag de vídeo HTML5.
                                        </video>
                                    ) : (
                                        <div className="text-slate-500 text-xs flex flex-col items-center gap-2">
                                            <i className="fas fa-film text-2xl"></i>
                                            <span>Nenhum vídeo gravado ainda. Inicie uma nova automação para capturar.</span>
                                        </div>
                                    )}
                                </div>

                                <div className="flex flex-wrap items-center justify-between text-xs text-slate-400 pt-2 border-t border-slate-800 gap-2">
                                    <div className="flex items-center gap-2">
                                        <span className="w-2 h-2 rounded-full bg-emerald-400"></span>
                                        <span>
                                            Tamanho: {(videoStatus.sizeBytes / (1024 * 1024)).toFixed(2)} MB • Formato WebM (1280x720)
                                        </span>
                                    </div>
                                    <a
                                        href="/recordings/latest_application.webm"
                                        download="ultima_candidatura.webm"
                                        className="px-3 py-1.5 rounded-lg bg-purple-950/80 hover:bg-purple-900 border border-purple-600/80 text-purple-300 font-semibold text-[11px] flex items-center gap-1.5 transition-all shadow-sm"
                                    >
                                        <i className="fas fa-download"></i> Baixar Arquivo WebM
                                    </a>
                                </div>
                            </div>
                        </div>
                    )}

                    {/* Modal Cadastrar Novo Link Salvo de Busca */}
                    {showNewSavedSearchModal && (
                        <div className="fixed inset-0 z-50 bg-black/80 backdrop-blur-sm flex items-center justify-center p-4">
                            <div className={`max-w-xl w-full border rounded-2xl p-5 shadow-2xl ${t.cardBg} border-indigo-700/80 space-y-4 animate-fadeIn`}>
                                <div className="flex items-center justify-between border-b border-slate-800 pb-3">
                                    <div className="flex items-center gap-2.5">
                                        <div className="w-8 h-8 rounded-lg bg-indigo-950 border border-indigo-600 flex items-center justify-center text-indigo-300">
                                            <i className="fas fa-bookmark"></i>
                                        </div>
                                        <div>
                                            <h3 className="font-bold text-sm text-slate-100">
                                                Salvar Novo Link de Busca (LinkedIn)
                                            </h3>
                                            <p className="text-[10.5px] text-slate-400">
                                                Cole a URL de uma busca ou sugestão do LinkedIn para reutilizá-la no robô
                                            </p>
                                        </div>
                                    </div>
                                    <button
                                        type="button"
                                        onClick={() => setShowNewSavedSearchModal(false)}
                                        className="text-slate-400 hover:text-white px-2.5 py-1 rounded-lg bg-black/40 hover:bg-black/60 border border-slate-800 text-xs transition-colors"
                                    >
                                        <i className="fas fa-times"></i>
                                    </button>
                                </div>

                                <form onSubmit={handleCreateSavedSearch} className="space-y-3.5">
                                    <div>
                                        <label className="block text-xs font-bold text-indigo-300 mb-1">
                                            Título / Nome do Filtro *
                                        </label>
                                        <input
                                            type="text"
                                            required
                                            value={newSearchTitle}
                                            onChange={(e) => setNewSearchTitle(e.target.value)}
                                            placeholder="Ex: Sugestão LinkedIn: Full Stack .NET (Preferências)"
                                            className="w-full bg-slate-950 border border-slate-700 focus:border-indigo-500 rounded-lg px-3 py-2 text-xs text-slate-100 focus:outline-none"
                                        />
                                    </div>

                                    <div>
                                        <label className="block text-xs font-bold text-indigo-300 mb-1">
                                            URL Completa de Busca do LinkedIn *
                                        </label>
                                        <textarea
                                            rows="3"
                                            required
                                            value={newSearchUrl}
                                            onChange={(e) => setNewSearchUrl(e.target.value)}
                                            placeholder="https://www.linkedin.com/jobs/search-results/?currentJobId=... ou https://www.linkedin.com/jobs/search/?..."
                                            className="w-full bg-slate-950 border border-slate-700 focus:border-indigo-500 rounded-lg p-2.5 text-[11px] font-mono text-slate-100 focus:outline-none resize-none"
                                        />
                                        <p className="text-[9.5px] text-slate-400 mt-1">
                                            Copie a URL diretamente da barra de endereço do seu navegador quando estiver na tela de vagas do LinkedIn.
                                        </p>
                                    </div>

                                    <div>
                                        <label className="block text-xs font-bold text-indigo-300 mb-1">
                                            Descrição / Anotações (Opcional)
                                        </label>
                                        <input
                                            type="text"
                                            value={newSearchDescription}
                                            onChange={(e) => setNewSearchDescription(e.target.value)}
                                            placeholder="Ex: Sugestão de vagas baseada em minhas qualificações de Senior Full Stack .NET"
                                            className="w-full bg-slate-950 border border-slate-700 focus:border-indigo-500 rounded-lg px-3 py-2 text-xs text-slate-100 focus:outline-none"
                                        />
                                    </div>

                                    <div className="flex items-center justify-end gap-2 pt-2 border-t border-slate-800">
                                        <button
                                            type="button"
                                            onClick={() => setShowNewSavedSearchModal(false)}
                                            className="px-4 py-2 rounded-xl text-xs font-semibold text-slate-400 hover:text-white bg-black/40 hover:bg-slate-900 border border-slate-800 transition-all cursor-pointer"
                                        >
                                            Cancelar
                                        </button>
                                        <button
                                            type="submit"
                                            disabled={savingSearchLoading}
                                            className="px-5 py-2 rounded-xl text-xs font-bold text-white bg-indigo-600 hover:bg-indigo-500 disabled:bg-slate-800 transition-all shadow-md flex items-center gap-1.5 cursor-pointer"
                                        >
                                            <i className="fas fa-save"></i>
                                            <span>{savingSearchLoading ? 'Salvando...' : 'Salvar Link'}</span>
                                        </button>
                                    </div>
                                </form>
                            </div>
                        </div>
                    )}

                    {/* Footer */}
                    <footer className="border-t border-slate-800/80 py-3 text-center text-xs text-slate-500">
                        JobHunter AI • .NET 8 • React • Microsoft Playwright • SQL Server
                    </footer>
                </div>
            );
        }

    window.__JobHunterApp = App;
})();
