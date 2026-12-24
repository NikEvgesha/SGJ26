// Bound to the private TerraMorphing spreadsheet. Run setup once as its owner.
function setup() {
  const book = SpreadsheetApp.getActiveSpreadsheet();
  const sheet = book.getSheetByName('Баги');
  if (!sheet || sheet.getRange('A1').getValue() !== 'ID отчёта' ||
      sheet.getRange('L1').getValue() !== 'Лог') throw Error('Проверь лист Баги');
  PropertiesService.getScriptProperties().setProperty('book',book.getId());
}

function doPost(e) {
  function reply(id) {
    return ContentService.createTextOutput(JSON.stringify({ok:!!id,id:id || ''}))
      .setMimeType(ContentService.MimeType.JSON);
  }
  const lock=LockService.getScriptLock();
  try {
    if (!e || !e.postData || e.postData.length>128000) return reply();
    const p=JSON.parse(e.postData.contents);
    if (!p || typeof p.id!=='string' || !/^TM-[0-9a-f]{16}$/.test(p.id) ||
        typeof p.description!=='string' || !p.description.trim() || p.description.length>600 ||
        typeof p.log!=='string' || !p.log.trim() || p.log.length>24000 ||
        typeof p.version!=='string' || !/^(editor|\d+\.\d+\.\d+)$/.test(p.version) || p.version.length>32 ||
        !['Меню','Хаб','Планета','Конец смены'].includes(p.stage) ||
        !['Хост','Гость','Соло'].includes(p.role) ||
        !Number.isInteger(p.players) || p.players<1 || p.players>8 ||
        !Number.isInteger(p.shift) || p.shift<0 || p.shift>2147483647) return reply();
    if (!lock.tryLock(5000)) return reply();
    const props=PropertiesService.getScriptProperties();
    const now=new Date();
    const day=now.toISOString().slice(0,10), minute=now.toISOString().slice(0,16);
    const quota=JSON.parse(props.getProperty('quota') || '{}');
    const daily=quota.day===day ? quota.daily : 0;
    const recent=quota.minute===minute ? quota.recent : 0;
    if (daily>=250 || recent>=20) return reply();
    props.setProperty('quota',JSON.stringify({day,minute,daily:daily+1,recent:recent+1}));
    const sheet=SpreadsheetApp.openById(props.getProperty('book')).getSheetByName('Баги');
    const last=Math.max(2,sheet.getLastRow());
    const prior=sheet.getRange(2,1,last-1,1).createTextFinder(p.id).matchEntireCell(true).matchCase(true).findNext();
    const row=prior ? prior.getRow() : last+1;
    if (row>sheet.getMaxRows()) sheet.insertRowsAfter(sheet.getMaxRows(),100);
    const attachment=sheet.getRange(row,12);
    if (!prior) {
      // Only fixed or validated values are typed. Escape formula prefixes in player text.
      const desc=p.description.trim().replace(/^[=+\-@]/,"'$&");
      const received=Utilities.formatDate(now,'UTC','yyyy-MM-dd HH:mm:ss');
      sheet.getRange(row,1,1,12).setValues([[p.id,desc,'Новый','','',received,
        p.version,p.stage,p.role,p.players,p.shift,'Журнал']]);
    }
    if (!prior || !attachment.getNote()) attachment.setNote(p.log);
    SpreadsheetApp.flush();
    return reply(p.id);
  } catch (error) {
    console.error(error.name);
    return reply();
  } finally {
    if (lock.hasLock()) lock.releaseLock();
  }
}

function onOpen() {
  SpreadsheetApp.getUi().createMenu('TerraMorphing')
    .addItem('Скачать лог выбранного бага','downloadLog').addToUi();
}

function downloadLog() {
  const sheet=SpreadsheetApp.getActiveSheet(), ui=SpreadsheetApp.getUi();
  if (sheet.getName()!=='Баги') return;
  const row=sheet.getActiveCell().getRow();
  const id=String(sheet.getRange(row,1).getValue());
  const log=sheet.getRange(row,12).getNote();
  if (!log || !/^TM-[0-9a-f]{16}$/.test(id)) return ui.alert('У этой строки нет журнала.');
  const url='data:text/plain;charset=utf-8;base64,'+Utilities.base64Encode(log,Utilities.Charset.UTF_8);
  const html='<a style="font:16px sans-serif" href="'+url+'" download="'+id+'.log">Скачать '+id+'.log</a>';
  ui.showModalDialog(HtmlService.createHtmlOutput(html).setWidth(350).setHeight(70),'Журнал игры');
}
