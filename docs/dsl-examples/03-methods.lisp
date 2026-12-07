;;; 3장. method — "큰 일을 작은 일로 어떻게 쪼개나? 방법이 여러 개면?"
;;; 실행: scripts/lisp/plan.sh docs/dsl-examples/03-methods.lisp
;;;
;;; ! 없는 task(go-to, fetch)는 method가 subtask로 쪼갠다.
;;; operator는 2장과 같다. 지름길 shelf-a <-> packing이 생겼다.
;;; 바꿔 볼 것: go-to의 one-step 갈래와 via-aisle 갈래 순서를 바꾸면,
;;; shelf-a에서 packing으로 갈 때 지름길 대신 aisle을 거친다.

(in-package :shop-user)

(defdomain warehouse-03
  (
   (:operator (!move ?r ?from ?to)
              ((at ?r ?from) (connected ?from ?to))
              ((at ?r ?from))
              ((at ?r ?to)))

   (:operator (!pick-up ?r ?b ?room)
              ((at ?r ?room) (at ?b ?room) (hand-empty ?r))
              ((at ?b ?room) (hand-empty ?r))
              ((holding ?r ?b)))

   (:operator (!drop ?r ?b ?room)
              ((at ?r ?room) (holding ?r ?b))
              ((holding ?r ?b))
              ((at ?b ?room) (hand-empty ?r)))

   ;; (:method 머리  갈래이름 precondition subtask들  갈래이름 precondition subtask들 ...)
   ;; 갈래는 if / else if처럼 동작한다: 위에서부터 precondition을 보고, 처음 맞는 갈래 하나만 쓴다.
   ;; 그 갈래로 쪼갠 길이 나중에 막혀도 다음 갈래로 돌아가지 않는다.
   ;; (돌아가서 다른 선택지를 시도하게 하려면 :method를 따로 정의한다 — 7장)
   (:method (go-to ?r ?to)
            already-there                       ; 이미 거기 있으면 할 일 없음
            ((at ?r ?to))
            ()
            one-step                            ; 바로 이어진 방
            ((at ?r ?from) (connected ?from ?to))
            ((!move ?r ?from ?to))
            via-aisle                           ; aisle을 거쳐서
            ((at ?r ?from) (connected ?from aisle) (connected aisle ?to))
            ((!move ?r ?from aisle) (!move ?r aisle ?to)))

   ;; 상자 하나를 ?to로 옮기기. 갈래가 하나면 이름을 생략해도 된다.
   (:method (fetch ?b ?to)
            ((robot ?r) (at ?b ?from))
            ((go-to ?r ?from)
             (!pick-up ?r ?b ?from)
             (go-to ?r ?to)
             (!drop ?r ?b ?to)))))

(defproblem ch03 warehouse-03
  ((robot r1) (at r1 dock) (hand-empty r1) (at box1 shelf-a)
   (connected dock aisle) (connected aisle dock)
   (connected aisle shelf-a) (connected shelf-a aisle)
   (connected aisle shelf-b) (connected shelf-b aisle)
   (connected aisle packing) (connected packing aisle)
   (connected shelf-a packing) (connected packing shelf-a))  ; 마지막 줄은 지름길
  ((fetch box1 packing)))
