'use strict';
const {test}=require('node:test'),assert=require('node:assert/strict'),vm=require('node:vm'),fs=require('node:fs'),path=require('node:path');
test('student import accepts readable headers without weakening field validation',()=>{
  const context=vm.createContext({window:{},document:{addEventListener(){}}});vm.runInContext(fs.readFileSync(path.join(__dirname,'../src/Bridgeway.Web/wwwroot/shared/js/student-import.js'),'utf8'),context);
  const normalize=context.window.BridgewayStudentImport.normalizeHeader;
  assert.equal(normalize(' Full name '),'name');assert.equal(normalize('STUDENT ID'),'studentId');assert.equal(normalize('Academic supervisor'),'supervisor');assert.equal(normalize('Cumulative GPA'),'gpa');assert.equal(normalize('email'),'email');
});
